using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Crystal.Native;
using Mir2.Companion;
using Mir2.Companions;
using S = ServerPackets;

internal static class CompanionPkSessionChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var profile = new CompanionProfile { Id = Guid.NewGuid(), Name = "PK决策", PkMode = "aggressive" };
        var events = new List<WorkerEvent>();
        var session = new CompanionSession(new(profile, "test", "private", true, "127.0.0.1", port, "test", "pk-run", CompanionProtocol.Fingerprint, "", "", "", 1),
            entry => { events.Add(entry); return Task.CompletedTask; });
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        FieldInfo Field(string name) => typeof(CompanionSession).GetField(name, flags)!;
        void Set(string name, object value) => Field(name).SetValue(session, value);
        var state = (GameState)Field("state").GetValue(session)!;
        var connection = (GameConnection)Field("connection").GetValue(session)!;
        await connection.Connect("127.0.0.1", port);
        using var peer = await listener.AcceptTcpClientAsync(); var stream = peer.GetStream();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        async Task<ClientPacketIds> Read()
        {
            var header = new byte[4]; await stream.ReadExactlyAsync(header, timeout.Token);
            var body = new byte[BitConverter.ToUInt16(header) - 4]; await stream.ReadExactlyAsync(body, timeout.Token);
            return (ClientPacketIds)BitConverter.ToInt16(header, 2);
        }
        async Task Handle() => await (Task)typeof(CompanionSession).GetMethod("HandlePk", flags)!.Invoke(session, [Environment.TickCount64, false])!;
        void Inspect(ushort level)
        {
            Set("pkInspectTarget", 2u); Set("pkInspectedAt", Environment.TickCount64);
            Set("pkInspection", new S.PlayerInspect { Name = "对手", Class = MirClass.Warrior, Level = level, Equipment = new UserItem[14] });
        }
        void Legal(bool attackable) => state.Apply(new S.AutomaticCombatTargets { MapIndex = 1, Targets = [new(2, 2, attackable, false)] });
        try
        {
            state.Apply(new S.MapInformation { MapIndex = 1 });
            state.Apply(new S.BaseStatsInfo { Stats = new BaseStats(MirClass.Warrior) { Stats = [new(Stat.HP) { Base = 100 }] } });
            state.Apply(new S.UserInformation { ObjectID = 1, Name = profile.Name, Class = MirClass.Warrior, Level = 40, HP = 100,
                Location = new(10, 10), Inventory = new UserItem[80], Equipment = new UserItem[14], QuestInventory = [] });
            state.Actors[2] = new Actor { Id = 2, Name = "对手", Kind = ObjectType.Player, Location = new(11, 10), Health = 100 };
            var map = (Client.MirObjects.MapReader)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Client.MirObjects.MapReader));
            map.Width = map.Height = 24; map.MapCells = new Client.MirObjects.CellInfo[24, 24];
            for (var x = 0; x < 24; x++) for (var y = 0; y < 24; y++) map.MapCells[x, y] = new();
            map.MapCells[9, 10].FrontImage = 0x8000; Set("map", map);
            var knowledge = new CompanionKnowledge("pk", 1, false, true, true, [], [], [], [], AllowPk: true, NoHero: true);
            session.Knowledge = knowledge;
            Set("attackMode", AttackMode.Group);
            await Handle();
            check(await Read() == ClientPacketIds.AutomaticCombatRequest && !stream.DataAvailable, "没有真实合法目标仍主动PK");
            Legal(true); await Handle();
            check(await Read() == ClientPacketIds.Inspect && !stream.DataAvailable, "主动对抗未先用原TCP查看公开实力");
            Inspect(20); await Handle();
            check(await Read() == ClientPacketIds.Attack && events.Any(entry => entry.Reason?.Contains("主动对抗") == true), "明显占优且合法时未发原攻击");
            Legal(false); await Handle();
            check(!stream.DataAvailable, "服务端不允许攻击仍发攻击");
            Legal(true); Set("aggressor", 2u); Set("aggressorUntil", Environment.TickCount64 + 15000); Set("attackMode", AttackMode.RedBrown);
            Inspect(40); await Handle();
            check(await Read() == ClientPacketIds.Attack, "可战胜的真实攻击者未反击");
            Inspect(70); await Handle();
            var until = (long)Field("pkRetreatUntil").GetValue(session)!;
            check(until > Environment.TickCount64 && await Read() == ClientPacketIds.Walk && !stream.DataAvailable, "强敌未走原移动撤退或仍发送攻击");
            await Handle();
            check(await Read() == ClientPacketIds.Walk, "撤退冷却期间又回头攻击");
            check((long)Field("pkRetreatUntil").GetValue(session)! == until, "每轮撤退无限延长而无法重新评估");
            Set("pkRetreatUntil", 0L); Inspect(20); state.User!.HP = 20; await Handle();
            check(await Read() == ClientPacketIds.Walk && !stream.DataAvailable && (long)Field("pkRetreatUntil").GetValue(session)! > Environment.TickCount64, "低血仍因为等级占优发攻击");
            state.User.HP = 100; Set("pkRetreatUntil", 0L); session.Knowledge = knowledge with { AllowPk = false }; await Handle();
            check(await Read() == ClientPacketIds.AutomaticCombatRequest && await Read() == ClientPacketIds.Walk && !stream.DataAvailable, "全局关闭PK后仍反击");
            session.Knowledge = knowledge; Set("aggressorUntil", 0L); profile.PkMode = "avoid"; Set("attackMode", AttackMode.Peace);
            await Handle(); check(!stream.DataAvailable, "避战模式仍主动挑衅");
            Set("pendingDuelInspection", 2u); typeof(CompanionSession).GetMethod("InvalidateSuggestions", flags)!.Invoke(session, []);
            check((uint)Field("pendingDuelInspection").GetValue(session)! == 0, "旧场景查看结果仍能触发切磋");
        }
        finally { await session.Stop(); }
    }
}
