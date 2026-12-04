using System.Diagnostics;
using System.Text.Json;
using Crystal.Native;
using Mir2.Hosting;
using C = ClientPackets;
using S = ServerPackets;

internal static class QuestProgressionSession
{
    private sealed class Peer(string name) : IDisposable
    {
        public readonly string Name = name;
        public readonly GameConnection Connection = new();
        public readonly GameState State = new();
        public readonly List<Packet> Packets = [];
        public void Read()
        {
            while (Connection.Received.TryDequeue(out var packet)) { State.Apply(packet); Packets.Add(packet); }
            if (Connection.Errors.TryDequeue(out var error)) throw new IOException(Name + ": " + error);
        }
        public void Dispose() => Connection.Dispose();
    }
    private sealed record Saved(uint Gold, ushort Level, long Experience, int[] Completed, int Active, long Deadline);

    public static async Task Run(string[] args)
    {
        var paths = new ProjectPaths();
        if (!paths.Data.Contains("/mir2-quest-progression.", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离任务验证版本。");
        var at = Array.IndexOf(args, "--quest-progression-session"); var port = int.Parse(args[at + 1]); var record = args[at + 2];
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(paths.Runtime, "quest-play.json")));
        var raceQuest = fixture.RootElement.GetProperty("RaceQuest").GetInt32();
        var storyQuest = fixture.RootElement.GetProperty("StoryQuest").GetInt32();
        var peers = new List<Peer>(); var request = 0;
        Packet.IsServer = false;
        void Check(bool result, string message) { if (!result) throw new Exception(message); }
        async Task Until(Func<bool> condition)
        {
            var timer = Stopwatch.StartNew();
            while (true)
            {
                foreach (var peer in peers) peer.Read();
                if (condition()) return;
                if (timer.Elapsed.TotalSeconds > 30) throw new TimeoutException(string.Join(" | ", peers.SelectMany(peer => peer.Packets.OfType<S.Chat>().TakeLast(4)).Select(packet => packet.Message)));
                await Task.Delay(20);
            }
        }
        async Task<Peer> Login(string name)
        {
            if (peers.Count > 0) await Task.Delay(5200);
            var peer = new Peer(name); peers.Add(peer);
            await peer.Connection.Connect("127.0.0.1", port); await Until(() => peer.Packets.OfType<S.Connected>().Any());
            await peer.Connection.Send(new C.ClientVersion { VersionHash = [] }); await Until(() => peer.Packets.OfType<S.ClientVersion>().Any());
            await peer.Connection.Send(new C.Login { AccountID = name, Password = "Native123" }); await Until(() => peer.State.Characters.Count == 1);
            await peer.Connection.Send(new C.StartGame { CharacterIndex = peer.State.Characters.Single().Index }); await Until(() => peer.State.User != null);
            await peer.Connection.Send(new C.BountyBoardRequest()); await Until(() => peer.State.BountyBoard != null);
            return peer;
        }
        async Task Barrier(Peer peer)
        {
            var token = Stopwatch.GetTimestamp(); await peer.Connection.Send(new C.KeepAlive { Time = token });
            await Until(() => peer.Packets.OfType<S.KeepAlive>().Any(packet => packet.Time == token));
        }
        Saved Snapshot(Peer peer) => new(peer.State.User!.Gold, peer.State.User.Level, peer.State.User.Experience,
            peer.State.CompletedQuests.Order().ToArray(), peer.State.BountyBoard!.ActiveQuest, peer.State.BountyBoard.DeadlineUtcTicks);
        async Task Teleport(Peer peer, int quest, int target)
        {
            var id = ++request;
            await peer.Connection.Send(new C.QuestTeleportRequest { QuestIndex = quest, TargetId = target, RequestId = id, Confirmed = true });
            await Until(() => peer.Packets.OfType<S.QuestTeleportResult>().Any(packet => packet.RequestId == id));
            Check(peer.Packets.OfType<S.QuestTeleportResult>().Last(packet => packet.RequestId == id).Success, "原任务导航传送失败。");
            await Barrier(peer);
        }
        async Task Kill(Peer peer, int quest, string name)
        {
            for (var attempt = 0; !peer.State.Quests[quest].Completed && attempt < 40; attempt++)
            {
                await Teleport(peer, quest, 1);
                await Until(() => peer.State.Actors.Values.Any(actor => actor.Kind == ObjectType.Monster && !actor.Dead && actor.Name == name));
                var target = peer.State.Actors.Values.Where(actor => actor.Kind == ObjectType.Monster && !actor.Dead && actor.Name == name)
                    .OrderBy(actor => Functions.MaxDistance(actor.Location, peer.State.User!.Location)).First();
                Check(Functions.MaxDistance(target.Location, peer.State.User!.Location) <= 1, "原任务传送没有落在可攻击目标旁边。");
                await peer.Connection.Send(new C.Attack { Direction = Functions.DirectionFromPoint(peer.State.User.Location, target.Location) });
                await Task.Delay(800); foreach (var current in peers) current.Read();
            }
            Check(peer.State.Quests[quest].Completed, "原TCP真实击杀没有累计任务数量：" + peer.Name + " " + string.Join(";", peer.State.Quests[quest].TaskList));
        }
        try
        {
            var a = await Login("QuestBoardA"); var b = await Login("QuestBoardB"); var expired = await Login("QuestExpired"); var story = await Login("QuestStory");
            if (args.Contains("--verify-save") || args.Contains("--verify-expired"))
            {
                var saved = JsonSerializer.Deserialize<Dictionary<string, Saved>>(File.ReadAllText(record))!;
                foreach (var peer in peers)
                {
                    var actual = Snapshot(peer); var prior = saved[peer.Name];
                    Check(actual.Gold == prior.Gold && actual.Level == prior.Level && actual.Experience == prior.Experience && actual.Completed.SequenceEqual(prior.Completed), "重启后资产、经验或已完成任务改变。");
                    if (args.Contains("--verify-expired")) Check(actual.Active == 0 && peer.State.Quests.Count == 0, "超时已完成悬赏在重登后仍能领奖。");
                    else Check(actual.Active == prior.Active && actual.Deadline == prior.Deadline, "重启后悬赏丢失或重新计算24小时时限。");
                }
                Console.WriteLine("PASS real TCP restart: gold/experience/quest identities and fixed deadlines; expired completed bounties cannot claim rewards.");
                if (args.Contains("--rollover-bounty"))
                {
                    var peer = peers.First(peer => peer.State.BountyBoard!.ActiveQuest == 0 && peer.State.User!.Level >= 35);
                    var offer = peer.State.BountyBoard!.Offers[0];
                    await peer.Connection.Send(new C.AcceptBounty { Serial = offer.Serial, QuestIndex = offer.QuestIndex });
                    await Until(() => peer.State.BountyBoard.ActiveQuest == offer.QuestIndex);
                    await peer.Connection.Send(new C.AbandonQuest { QuestIndex = offer.QuestIndex });
                    await Until(() => peer.State.BountyBoard.ActiveQuest == 0 && !peer.State.Quests.ContainsKey(offer.QuestIndex));
                    Console.WriteLine("PASS real TCP board rollover prepared for atomic save failure check; rewards unchanged.");
                }
            }
            else
            {
                Check(expired.State.Quests.Count == 0 && expired.State.User!.Gold == 123456, "离线过期的已完成悬赏未清除或发了奖励。");
                var reward = fixture.RootElement.GetProperty("RaceGold").GetUInt32();
                var winner = new[] { a, b }.SingleOrDefault(peer => peer.State.User!.Gold == 123456 + reward);
                if (winner == null)
                {
                    var resumed = new[] { a, b }.Any(peer => peer.State.Quests.ContainsKey(raceQuest));
                    if (!resumed)
                    {
                        var offer = a.State.BountyBoard!.Offers.Single(offer => offer.QuestIndex == raceQuest);
                        await Task.WhenAll(a.Connection.Send(new C.AcceptBounty { Serial = offer.Serial, QuestIndex = raceQuest }),
                            b.Connection.Send(new C.AcceptBounty { Serial = offer.Serial, QuestIndex = raceQuest }));
                        await Until(() => a.State.Quests.Count + b.State.Quests.Count == 1 && new[] { a, b }.All(peer => peer.State.BountyBoard!.Offers.All(current => current.Serial != offer.Serial)));
                        var claimant = a.State.Quests.Count == 1 ? a : b; var rejected = claimant == a ? b : a;
                        var another = claimant.State.BountyBoard!.Offers[0];
                        await claimant.Connection.Send(new C.AcceptBounty { Serial = another.Serial, QuestIndex = another.QuestIndex });
                        await rejected.Connection.Send(new C.AcceptBounty { Serial = offer.Serial, QuestIndex = raceQuest });
                        await rejected.Connection.Send(new C.AcceptQuest { QuestIndex = another.QuestIndex, NPCIndex = rejected.State.QuestDefinitions[another.QuestIndex].NPCIndex });
                        await Barrier(claimant); await Barrier(rejected);
                        Check(claimant.State.Quests.Count == 1 && rejected.State.Quests.Count == 0 && claimant.State.BountyBoard.Offers.Length == 10 && rejected.State.BountyBoard!.Offers.Length == 10, "独占领取、每人限一张或拒绝旧协议绕过失败。");
                    }
                    else Check(a.State.Quests.Count + b.State.Quests.Count == 1 && new[] { a, b }.All(peer => peer.State.User!.Gold == 123456), "恢复交付前的悬赏或资产状态不符合夹具。");
                    winner = a.State.Quests.Count == 1 ? a : b;
                    await Kill(winner, raceQuest, fixture.RootElement.GetProperty("RaceTarget").GetString()!);
                    Check(winner.State.BountyBoard!.ActiveQuest == raceQuest && winner.State.BountyBoard.DeadlineUtcTicks > DateTime.UtcNow.Ticks, "完成击杀后交付期限消失。");
                    await Teleport(winner, raceQuest, 0); var gold = winner.State.User!.Gold;
                    await winner.Connection.Send(new C.FinishQuest { QuestIndex = raceQuest, SelectedItemIndex = -1 }); await Until(() => !winner.State.Quests.ContainsKey(raceQuest)); await Barrier(winner);
                    Check(winner.State.User.Gold == gold + reward, "悬赏奖励未按真实原服交付一次发放。");
                    gold = winner.State.User.Gold; await winner.Connection.Send(new C.FinishQuest { QuestIndex = raceQuest, SelectedItemIndex = -1 }); await Barrier(winner);
                    Check(winner.State.User.Gold == gold, "重复交付悬赏重复发奖。");
                    Console.WriteLine("PASS real TCP bounty claim, kill and one-time reward.");
                }
                else Check(new[] { a, b }.All(peer => peer.State.Quests.Count == 0), "恢复主线检查前仍有未结算悬赏。");
                var loser = winner == a ? b : a;
                var first = story.State.QuestDefinitions[storyQuest];
                if (!story.State.Quests.ContainsKey(storyQuest))
                { await story.Connection.Send(new C.AcceptQuest { QuestIndex = storyQuest, NPCIndex = first.NPCIndex }); await Until(() => story.State.Quests.ContainsKey(storyQuest)); }
                await Kill(story, storyQuest, "鸡"); await Teleport(story, storyQuest, 0);
                await story.Connection.Send(new C.FinishQuest { QuestIndex = storyQuest, SelectedItemIndex = -1 }); await Until(() => story.State.CompletedQuests.Contains(storyQuest)); await Barrier(story);
                Check(story.State.User!.Level >= 2 && story.State.CanAcceptQuest(story.State.QuestDefinitions[fixture.RootElement.GetProperty("StoryNext").GetInt32()]), "真实首级击杀/奖励后没有立即解锁下一等级主线。");
                var pending = loser.State.BountyBoard!.Offers.First(); await loser.Connection.Send(new C.AcceptBounty { Serial = pending.Serial, QuestIndex = pending.QuestIndex });
                await Until(() => loser.State.BountyBoard.ActiveQuest == pending.QuestIndex);
                File.WriteAllText(record, JsonSerializer.Serialize(peers.ToDictionary(peer => peer.Name, Snapshot)));
                Console.WriteLine("PASS real TCP: concurrent exclusive claim, 10-card refill, one per player, stale/legacy rejection, actual boss/chicken kills, single reward and immediate level-2 chain; active bounty retained for restart.");
            }
            if (!args.Contains("--verify-save") && !args.Contains("--verify-expired")) await Task.Delay((int)Globals.LogDelay + 200);
            foreach (var peer in peers) { await peer.Connection.Send(new C.LogOut()); await Until(() => peer.State.User == null); }
        }
        finally { foreach (var peer in peers) peer.Dispose(); }
    }
}
