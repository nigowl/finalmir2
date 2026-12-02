using System.Diagnostics;
using System.Text.Json;
using Crystal.Native;
using Mir2.Hosting;
using C = ClientPackets;
using S = ServerPackets;

internal static class HeroSkillReloadSession
{
    internal static async Task Run(string[] args)
    {
        if (!new ProjectPaths().Data.Contains("/mir2-adventure.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离英雄补学验证。");
        var at = Array.IndexOf(args, "--hero-skill-reload-session"); var port = int.Parse(args[at + 1]); var record = args[at + 2];
        var restored = args.Contains("--verify-save");
        var records = restored ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(record))! : new();
        Packet.IsServer = false;
        foreach (var job in Enum.GetValues<MirClass>())
        {
            using var connection = new GameConnection(); var state = new GameState(); var packets = new List<Packet>();
            async Task Until(Func<bool> ready)
            {
                var timer = Stopwatch.StartNew();
                while (true)
                {
                    while (connection.Received.TryDequeue(out var packet)) { state.Apply(packet); packets.Add(packet); }
                    if (ready()) return;
                    if (connection.Errors.TryDequeue(out var error)) throw new IOException(error);
                    if (timer.Elapsed.TotalSeconds > 30) throw new TimeoutException(job + " " + string.Join(" / ", packets.OfType<S.Chat>().TakeLast(5).Select(p => p.Message)));
                    await Task.Delay(20);
                }
            }
            string Snapshot() => JsonSerializer.Serialize(new { state.User!.Gold,
                Bag = state.User.Inventory.Where(item => item != null).Select(item => new { item.UniqueID, item.ItemIndex, item.Count }),
                Skills = state.Hero!.Magics.OrderBy(m => m.Spell).Select(m => new { m.Spell, m.Level, m.Experience, m.Key }) });
            await connection.Connect("127.0.0.1", port); await Until(() => packets.OfType<S.Connected>().Any());
            await connection.Send(new C.ClientVersion { VersionHash = [] }); await Until(() => packets.OfType<S.ClientVersion>().Any());
            await connection.Send(new C.Login { AccountID = HeroSkillReloadFixture.Account(job), Password = "Native123" }); await Until(() => packets.OfType<S.LoginSuccess>().Any());
            await connection.Send(new C.StartGame { CharacterIndex = state.Characters.Single().Index });
            await Until(() => state.User != null && state.Hero != null && state.HeroState == HeroSpawnState.Summoned);
            var learned = state.Hero!.Magics.Single(m => m.Spell == HeroSkillReloadFixture.Selected[(int)job]);
            var old = state.Hero.Magics.Single(m => m.Spell == HeroSkillReloadFixture.Existing[(int)job]);
            if (learned.Level != 0 || old.Level != 2 || old.Experience != 123 || old.Key != 20 || state.User!.Inventory[6].Count != 2 || state.User.Gold != 12345)
                throw new Exception(job + "补学重置旧技能或消耗共用背包/金币。");
            if (restored)
            { if (Snapshot() != records[job.ToString()]) throw new Exception(job + "完整重启后技能/物品不一致。"); }
            else
            {
                await connection.Send(new C.MagicKey { Spell = learned.Spell, Key = 19 }); learned.Key = 19;
                var barrier = Environment.TickCount64; await connection.Send(new C.KeepAlive { Time = barrier });
                await Until(() => packets.OfType<S.KeepAlive>().Any(p => p.Time == barrier));
                var before = Snapshot();
                await connection.Send(new C.Chat { Message = "@SUMMONHERO" }); await Until(() => state.HeroState == HeroSpawnState.Unsummoned);
                await Task.Delay(1600); await connection.Send(new C.Chat { Message = "@SUMMONHERO" });
                await Until(() => state.HeroState == HeroSpawnState.Summoned && state.Hero != null);
                if (Snapshot() != before) throw new Exception(job + "重复召唤改变技能等级/熟练度/快捷键或资产。");
                records[job.ToString()] = Snapshot();
            }
            packets.RemoveAll(p => p is S.LogOutSuccess); await connection.Send(new C.LogOut()); await Until(() => packets.OfType<S.LogOutSuccess>().Any());
            Console.WriteLine($"PASS {job} hero login{(restored ? " after full restart" : "/resummon")}: actual selected skill, existing XP/hotkeys and shared assets preserved.");
            await Task.Delay(5200);
        }
        if (!restored) File.WriteAllText(record, JsonSerializer.Serialize(records));
    }
}
