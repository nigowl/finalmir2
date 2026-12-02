using Mir2.Companions;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.ConsoleHost;

public sealed partial class CompanionService
{
    private sealed class OfflineLive
    {
        public required Guid Id;
        public required CompanionRecord Record;
        public string Session = Guid.NewGuid().ToString("N");
        public string State = "连接中", Reason = "等待原协议登录";
        public DateTimeOffset Started = DateTimeOffset.UtcNow, NextKnowledge;
        public DateTimeOffset Heartbeat = DateTimeOffset.UtcNow;
        public DateTimeOffset? StoppingAt;
        public MirNetwork.MirConnection? Connection;
        public bool Stopping, WorkerStopped, Entered;
        public KnownGoal? Goal;
        public string KnowledgeRevision = "";
    }

    private readonly Dictionary<int, OfflineLive> offlineLive = [];
    private readonly Dictionary<int, DateTimeOffset> offlineRetryAt = [];

    private bool HandleOfflineHosting(WorkerEvent e)
    {
        var pair = offlineLive.FirstOrDefault(p => p.Value.Id == e.Id);
        if (pair.Value == null) return false;
        var (characterId, active) = pair;
        if (e.Session.Length > 0 && e.Session != active.Session) return true;
        active.Heartbeat = DateTimeOffset.UtcNow;
        var character = Envir.Main.CharacterList.FirstOrDefault(c => c.Index == characterId);
        if (e.Kind is "status" or "heartbeat") { active.State = e.State; active.Reason = e.Reason; }
        if (e.Kind == "entered")
        {
            if (character?.Player == null || !character.Player.Connection.OfflineHostingLogin)
            { active.Stopping = true; active.StoppingAt = DateTimeOffset.UtcNow; active.Reason = "角色已被其他登录接管"; return true; }
            active.Connection = character.Player.Connection;
            active.Entered = true; active.State = "托管中"; active.Reason = "使用原账号与角色运行";
        }
        if (e.Kind == "failed")
        {
            active.Reason = e.Reason;
            active.Stopping = true;
            active.StoppingAt ??= DateTimeOffset.UtcNow;
            var returning = character?.AccountInfo?.Connection is { OfflineHostingLogin:false } ||
                character?.Player?.Connection is { OfflineHostingLogin:false };
            if (e.Recoverable) offlineRetryAt[characterId] = DateTimeOffset.UtcNow.AddSeconds(30);
            else if(!returning)
            {
                OfflineHostingRegistry.Remove(characterId);
                if (character != null) { character.OfflineHosting = false; character.OfflineHostingUntil = DateTime.MinValue; Envir.Main.SaveAccounts(); }
                MessageQueue.Instance.Enqueue($"离线托管已停止：{character?.Name ?? characterId.ToString()}；{e.Reason}");
            }
        }
        if (e.Kind == "stopped") active.WorkerStopped = true;
        if (e.Kind == "stopped" && character?.AccountInfo != null)
        {
            OfflineHostingRegistry.CancelExpectedLogin(character.AccountInfo.Index);
            if(!offlineRetryAt.TryGetValue(characterId,out var retry)||retry<=DateTimeOffset.UtcNow)
                OfflineHostingRegistry.Remove(characterId);
        }
        return true;
    }

    private void PlanOfflineHosting(List<WorkerCommand> commands, DateTimeOffset now)
    {
        var world = Envir.Main;
        var due = offlineLive.Keys.ToHashSet();
        var accountsChanged=false;
        void ClearHosting(CharacterInfo character)
        {
            OfflineHostingRegistry.Remove(character.Index);
            if(character.OfflineHostingUntil!=DateTime.MinValue)
            {character.OfflineHostingUntil=DateTime.MinValue;accountsChanged=true;}
        }
        var serviceEnabled = store.Settings.Enabled && store.LoadError == null && runtimeError == null;
        var cap = serviceEnabled ? Settings.MaxOfflineHostingOnline : 0;
        if(cap==0)
        {
            foreach(var character in world.CharacterList.Where(c=>c.OfflineHostingUntil!=DateTime.MinValue))
                ClearHosting(character);
        }
        var excess = offlineLive.Where(p => !p.Value.Stopping).OrderBy(p => p.Value.Started).Skip(Math.Max(0, cap)).Select(p => p.Key).ToHashSet();
        foreach (var (characterId, active) in offlineLive.ToArray())
        {
            var character = world.CharacterList.FirstOrDefault(c => c.Index == characterId);
            var account = character?.AccountInfo;
            var deadline = character == null ? DateTimeOffset.MinValue : HostingDeadline(character);
            if (active.WorkerStopped)
            {
                if(account!=null)OfflineHostingRegistry.CancelExpectedLogin(account.Index);
                if(!offlineRetryAt.TryGetValue(characterId,out var retry)||retry<=now)
                    OfflineHostingRegistry.Remove(characterId);
                offlineLive.Remove(characterId);
                continue;
            }
            if (!active.Stopping && (character == null || !character.OfflineHosting || deadline <= now || cap == 0 || excess.Contains(characterId) ||
                now-active.Heartbeat>TimeSpan.FromSeconds(30) ||
                character.Player != null && !character.Player.Connection.OfflineHostingLogin ||
                active.Connection != null && account?.Connection != active.Connection && character.Player == null ||
                active.Connection == null && active.Started.AddSeconds(5) < now && account?.Connection != null &&
                !account.Connection.OfflineHostingLogin && !account.OfflineHostingHandoff))
            {
                active.Stopping = true;
                active.StoppingAt = now;
                if(now-active.Heartbeat>TimeSpan.FromSeconds(30))offlineRetryAt[characterId]=now.AddSeconds(30);
                if((cap==0||excess.Contains(characterId))&&character!=null&&character.OfflineHostingUntil!=DateTime.MinValue)
                    ClearHosting(character);
                active.Reason = character?.Player != null ? "玩家重新登录，托管已交还角色" : deadline <= now ? "达到服务器设置的连续托管时长" : "托管资格或并发名额已变化";
            }
            if (active.Stopping)
            {
                if(active.WorkerStopped)continue;
                if(active.StoppingAt!=null&&now-active.StoppingAt>TimeSpan.FromSeconds(30))
                {commands.Add(new("recover-worker"));continue;}
                commands.Add(new("retire", Id: active.Id));
                continue;
            }
            due.Add(characterId);
        }

        foreach (var character in world.CharacterList.Where(c => c.OfflineHosting && c.Player == null && !due.Contains(c.Index)).ToArray())
        {
            var host = LocalHost();
            var deadline = HostingDeadline(character);
            if(deadline<=now||!serviceEnabled||!Settings.AllowLogin||runtime.Stopping||
                Envir.IPBlocks.TryGetValue(host,out var banned)&&banned>world.Now)
            {ClearHosting(character);continue;}
            if(!OfflineHostingRules.HasSlot(cap,offlineLive.Count,store.Settings.MaxOnline,live.Count+offlineLive.Count))
            {ClearHosting(character);continue;}
            if(offlineRetryAt.GetValueOrDefault(character.Index)>now||now<nextConnect)continue;
            if (store.Records.Values.Any(r => r.CharacterId == character.Index && live.ContainsKey(r.Profile.Id))) continue;
            if (!OfflineHostingRegistry.TryGet(character.Index, out var credential) || credential.AccountId != character.AccountInfo?.Index)
            {ClearHosting(character);continue;}
            var account = character.AccountInfo;
            if (account == null || account.AdminAccount || account.Banned && account.ExpiryDate > world.Now ||
                account.RequirePasswordChange || account.Connection != null && !account.OfflineHostingHandoff)
            {ClearHosting(character);continue;}
            if(offlineLive.Values.Any(active=>active.Record.AccountId==account.Index)||live.Keys.Any(id=>store.Get(id).AccountId==account.Index))continue;
            var reclaimed = account.OfflineHostingHandoff ? 1 : 0;
            var reclaimedSameIp = account.OfflineHostingHandoff && account.Connection?.IPAddress == host ? 1 : 0;
            if (world.Connections.Count - reclaimed >= Settings.MaxUser - store.Settings.ReservePlayers ||
                world.Connections.Count(c => c.IPAddress == host) - reclaimedSameIp >= Math.Max(0, Settings.MaxIP - 1))
            {ClearHosting(character);continue;}
            if (!worker.Running || !handshaken)
            {
                if (!commands.Any(c => c.Kind == "prepare")) commands.Add(new("prepare"));
                break;
            }

            var profile = new CompanionProfile
            {
                Id = Guid.NewGuid(), Name = character.Name, Class = (int)character.Class, Gender = (int)character.Gender,
                Enabled = true, Scheduled = false, Chat = false, AcceptGroup = true, Goal = "均衡发展",
                DeathLimit = 10, Traits = new(70, 10, 25, 35, 45, 40, 65, 50, 60)
            };
            var record = new CompanionRecord { Profile = profile, Account = credential.Account, Password = credential.Password,
                AccountId = account.Index, CharacterId = character.Index, Registered = true, Desired = "run" };
            var id = profile.Id;
            var active = new OfflineLive { Id = id, Record = record };
            offlineLive.Add(character.Index, active);
            offlineRetryAt.Remove(character.Index);
            var claim = OfflineHostingRegistry.ExpectLogin(account.Index);
            var resource = "http://" + (host.Contains(':') ? "[" + host + "]" : host) + ":" + (Environment.GetEnvironmentVariable("MIR2_RESOURCE_PORT") ?? "5080");
            var cache = Path.Combine(paths.Runtime, "cache", "companions");
            commands.Add(new("start", new(store.Public(record), credential.Account, credential.Password, true, host, runtime.GamePort,
                paths.VersionId, active.Session, CompanionProtocol.Fingerprint, resource, runtime.AssetVersion, cache, character.Index, 0, claim), Id: id));
            nextConnect=now.AddSeconds(Math.Max(6,Settings.IPBlockSeconds+1));
            break;
        }
        if(accountsChanged)world.SaveAccounts();
    }

    private static DateTimeOffset HostingDeadline(CharacterInfo character)
    {
        if(character.OfflineHostingUntil==DateTime.MinValue)return DateTimeOffset.MinValue;
        var saved=new DateTimeOffset(character.OfflineHostingUntil.ToUniversalTime());
        return OfflineHostingRules.Deadline(new DateTimeOffset(character.LastLogoutDate.ToUniversalTime()),saved,Settings.MaxOfflineHostingHours);
    }

    private WorkerCommand? PlanOfflineKnowledge(DateTimeOffset now)
    {
        var next = offlineLive.Where(p => !p.Value.Stopping && p.Value.Entered && p.Value.NextKnowledge <= now)
            .OrderBy(p => p.Value.NextKnowledge).FirstOrDefault();
        if (next.Value == null || runtime.Stopping) return null;
        var active = next.Value; active.NextKnowledge = now.AddSeconds(3);
        var knowledge = CompanionKnowledgeReader.Read(active.Record, new HashSet<string>(), store.Records.Values.ToArray(),
            store.Settings.AllowPk, active.Goal);
        if (knowledge == null || knowledge.Revision == active.KnowledgeRevision) return null;
        active.Goal = knowledge.Goal; active.KnowledgeRevision = knowledge.Revision;
        knowledge = knowledge with { AllowPk = store.Settings.AllowPk, Revision = knowledge.Revision + "/offline" };
        return new("knowledge", Id: active.Id, Knowledge: knowledge);
    }
}
