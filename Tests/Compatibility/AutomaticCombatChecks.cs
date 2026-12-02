using Crystal.Native;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

internal static class AutomaticCombatChecks
{
    private sealed class Player : PlayerObject { public readonly List<Packet> Sent = []; public override void Enqueue(Packet packet) => Sent.Add(packet); }

    public static void Run(Action<bool, string> check)
    {
        var state = new GameState();
        state.Apply(new S.MapInformation { MapIndex = 17 });
        state.Apply(new S.UserInformation { ObjectID = 1, Inventory = [], Equipment = new UserItem[14], QuestInventory = [] });
        foreach (var (id, kind) in new[] { (2u, ObjectType.Monster), (3u, ObjectType.Monster), (4u, ObjectType.Player), (5u, ObjectType.Player), (6u, ObjectType.Player), (7u, ObjectType.Monster) })
            state.Actors[id] = new Actor { Id = id, Kind = kind, Location = new((int)id, 0) };
        state.Actors[7].MasterObjectId = 4;
        void Snapshot(bool allowed = true) => state.Apply(new S.AutomaticCombatTargets { MapIndex = 17, Targets = [
            new(2, 0, true, false), new(3, 0, true, true), new(4, 4, allowed, false), new(5, 1, true, false), new(6, 6, true, false), new(7, 4, true, false)] });
        Snapshot(); var now = Environment.TickCount64; var preferences = new ClientPreferences();
        uint[] Targets(long? time = null) => ClientAutomation.Targets(state, preferences, time ?? Environment.TickCount64).Select(actor => actor.Id).ToArray();
        check(Targets().SequenceEqual(new uint[] { 2, 3 }), "默认挂机主动攻击玩家、英雄或召唤物");
        preferences.SkipOwnedMonsters = true;
        check(Targets().SequenceEqual(new uint[] { 2 }), "不打已归属怪没有过滤他人经验归属");
        check(Targets(now + 1600).Length == 0, "过期的归属信息仍用于自动选怪");
        preferences.SkipOwnedMonsters = false; preferences.AutoRetaliate = true;
        check(!Targets().Contains(4u), "未受攻击就因反击选项主动PK");
        state.Apply(new S.Struck { AttackerID = 4 });
        check(Targets().First() == 4 && !Targets().Contains(5u) && !Targets().Contains(6u), "反击没有优先攻击者或选中自己英雄/无关玩家");
        Snapshot(false);
        check(!Targets().Contains(4u), "反击绕过服务端攻击模式/安全区权限");
        Snapshot(); preferences.AutoRetaliate = false; preferences.AttackPlayers = true;
        check(Targets().Contains(4u) && Targets().Contains(6u) && !Targets().Contains(5u), "主动攻击没有使用服务端合法玩家清单或误选本人英雄");
        preferences.AttackPlayers = false; preferences.AutoRetaliate = true;
        state.Apply(new S.Struck { AttackerID = 7 });
        check(state.RecentAttacker(4, Environment.TickCount64), "召唤物攻击没有关联到真实控制者");
        check(!state.RecentAttacker(4, Environment.TickCount64 + 10001), "过期攻击者导致无限追杀");
        state.Apply(new S.AutomaticCombatTargets { MapIndex = 99, Targets = [new(6, 6, true, false)] });
        check(!Targets().Contains(6u), "其他地图的目标信息覆盖当前地图");
        state.Apply(new S.Death());
        check(!state.RecentAttacker(4, Environment.TickCount64) && state.AutomaticCombatInfo(2, Environment.TickCount64) == null, "死亡未清理反击/归属状态");
        WireAndPreferences(check);
        ServerPermissions(check);
    }

    private static void WireAndPreferences(Action<bool, string> check)
    {
        var previous = Packet.IsServer;
        try
        {
            Packet.IsServer = false;
            var packet = new S.AutomaticCombatTargets { MapIndex = 17, Targets = [new(2, 4, true, true)] };
            var decoded = Packet.ReceivePacket(packet.GetPacketBytes().ToArray(), out var extra) as S.AutomaticCombatTargets;
            check(decoded?.MapIndex == 17 && decoded.Targets.SequenceEqual(packet.Targets) && extra.Length == 0, "挂机目标信息原TCP序列化错误");
            var malformed = new S.AutomaticCombatTargets().GetPacketBytes().ToArray(); malformed[8] = 1; malformed[9] = 2;
            var rejected = false;
            try { Packet.ReceivePacket(malformed, out _); } catch (InvalidDataException) { rejected = true; }
            check(rejected, "超限挂机目标清单未在读取边界拒绝");
            Packet.IsServer = true;
            check(Packet.ReceivePacket(new ClientPackets.AutomaticCombatRequest { Enabled = true }.GetPacketBytes().ToArray(), out _) is
                ClientPackets.AutomaticCombatRequest { Enabled: true }, "挂机信息订阅原TCP序列化错误");
        }
        finally { Packet.IsServer = previous; }
        var defaults = System.Text.Json.JsonSerializer.Deserialize<ClientPreferences>("{}")!;
        check(!defaults.AutoRetaliate && !defaults.AttackPlayers && !defaults.SkipOwnedMonsters, "新挂机选项默认主动开启");
        var saved = System.Text.Json.JsonSerializer.Deserialize<ClientPreferences>(System.Text.Json.JsonSerializer.Serialize(
            new ClientPreferences { AutoRetaliate = true, AttackPlayers = true, SkipOwnedMonsters = true }))!;
        saved.Normalize(); check(saved.AutoRetaliate && saved.AttackPlayers && saved.SkipOwnedMonsters, "保存/规范化丢失挂机选项");
    }

    private static void ServerPermissions(Action<bool, string> check)
    {
        var map = new Map(new MapInfo { Index = -73 }) { Width = 7, Height = 7, Cells = new Cell[7, 7] };
        for (var y = 0; y < 7; y++) for (var x = 0; x < 7; x++) map.Cells[x, y] = new Cell();
        Player Make(string name, int x)
        {
            var player = new Player { Info = new CharacterInfo { Name = name, Level = 20, HP = 100 }, Account = new AccountInfo(), CurrentMap = map,
                CurrentLocation = new(x, 3), Stats = new Stats { [Stat.HP] = 100 }, AMode = AttackMode.All };
            player.Node = new LinkedListNode<MapObject>(player); map.AddObject(player); return player;
        }
        var viewer = Make("自动战斗甲", 2); var other = Make("自动战斗乙", 3);
        var monster = MonsterObject.GetMonster(new MonsterInfo { AI = 0, Name = "归属试炼怪", Stats = new Stats { [Stat.HP] = 50 } });
        monster.CurrentMap = map; monster.CurrentLocation = new(4, 3); monster.Node = new LinkedListNode<MapObject>(monster); monster.SetHP(50); map.AddObject(monster);
        try
        {
            check(viewer.ReadAutomaticCombatTarget(other).CanAttack, "原全体模式合法玩家被拒绝");
            viewer.AMode = AttackMode.Peace; check(!viewer.ReadAutomaticCombatTarget(other).CanAttack, "目标信息绕过原和平模式");
            viewer.AMode = AttackMode.All; other.InSafeZone = true; check(!viewer.ReadAutomaticCombatTarget(other).CanAttack, "目标信息绕过原安全区");
            other.InSafeZone = false; map.Info.NoFight = true; check(!viewer.ReadAutomaticCombatTarget(other).CanAttack, "目标信息绕过原禁战地图"); map.Info.NoFight = false;
            monster.EXPOwner = other; monster.EXPOwnerTime = Envir.Main.Time + 5000;
            check(viewer.ReadAutomaticCombatTarget(monster).OwnedByOthers, "未读取原怪物经验归属");
            monster.EXPOwner = viewer; check(!viewer.ReadAutomaticCombatTarget(monster).OwnedByOthers, "自己的经验归属被排除");
            monster.EXPOwner = other; viewer.GroupMembers = [viewer, other];
            check(!viewer.ReadAutomaticCombatTarget(monster).OwnedByOthers, "同队经验归属被排除");
            viewer.GroupMembers = null!; monster.EXPOwnerTime = Envir.Main.Time - 1;
            check(!viewer.ReadAutomaticCombatTarget(monster).OwnedByOthers, "过期归属没有释放");
            viewer.SetAutomaticCombatInformation(true);
            typeof(PlayerObject).GetMethod("ProcessAutomaticCombatInformation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(viewer, null);
            check(viewer.Sent.OfType<S.AutomaticCombatTargets>().Single().Targets.Any(target => target.ObjectID == other.ObjectID), "启用后没有发送真实视野目标信息");
            viewer.SetAutomaticCombatInformation(false); var count = viewer.Sent.Count;
            typeof(PlayerObject).GetMethod("ProcessAutomaticCombatInformation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(viewer, null);
            check(viewer.Sent.Count == count, "关闭订阅仍发送挂机目标信息");
        }
        finally { map.RemoveObject(monster); map.RemoveObject(viewer); map.RemoveObject(other); }
    }
}
