using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Crystal.Native;
using Mir2;
using Mir2.Companion;
using Mir2.Companions;
using C = ClientPackets;
using S = ServerPackets;

internal static class CompanionGuildMaintenanceChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var profile = new CompanionProfile { Id = Guid.NewGuid(), Name = "维护测试", Guilds = new() { Mode = "create" } };
        var events = new List<WorkerEvent>();
        var session = new CompanionSession(new(profile, "test", "private", true, "127.0.0.1", port, "test", "test", CompanionProtocol.Fingerprint, "", "", "", 1), value => { events.Add(value); return Task.CompletedTask; });
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(CompanionSession);
        var state = (GameState)type.GetField("state", flags)!.GetValue(session)!;
        var connection = (GameConnection)type.GetField("connection", flags)!.GetValue(session)!;
        async Task<bool> Maintain(long now) => await (Task<bool>)type.GetMethod("MaintainGuild", flags)!.Invoke(session, [now])!;
        await connection.Connect("127.0.0.1", port); using var peer = await listener.AcceptTcpClientAsync(); var stream = peer.GetStream();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        async Task<Packet> Read()
        {
            var header = new byte[4]; await stream.ReadExactlyAsync(header, timeout.Token);
            var bytes = new byte[BitConverter.ToUInt16(header)]; header.CopyTo(bytes, 0); await stream.ReadExactlyAsync(bytes.AsMemory(4), timeout.Token);
            var previous = Packet.IsServer;
            try { Packet.IsServer = true; return Packet.ReceivePacket(bytes, out _); }
            finally { Packet.IsServer = previous; }
        }
        try
        {
            state.Apply(new S.MapInformation { MapIndex = 1 });
            state.Apply(new S.UserInformation { ObjectID = 1, Name = profile.Name, HP = 100, Inventory = new UserItem[80], Equipment = new UserItem[14], QuestInventory = [] });
            state.Apply(new S.GuildStatus { GuildName = "原行会", MyRankId = 0, MyOptions = (GuildRankOptions)255 });
            var plan = new KnownGuildMaintenance("原行会", "legion", [], []);
            var knowledge = new CompanionKnowledge("test", 1, false, true, true, [], [], [], [], Guild: new("member", "原行会", "", "", true, Maintenance: plan));
            session.Knowledge = knowledge;
            check(await Maintain(1000) && await Read() is C.RequestGuildInfo { Type: 1 } && await Read() is C.RequestGuildInfo { Type: 0 }, "未读取真实成员及公告就开始维护");
            check(!await Maintain(1001) && !stream.DataAvailable, "未满一秒反复读取成员公告");
            state.GuildMembersDirty = state.GuildNoticeDirty = false;
            check(await Maintain(2000) && await Read() is C.Chat { Message: "@GUILDAUTOTEMPLATE legion" }, "陪玩模板没有使用受保护命令");
            var template = GuildRankTemplates.Find("legion")!;
            state.GuildRanks.AddRange(template.Ranks.Select((name, index) => new GuildRank { Index = index, Name = name, Options = GuildRankTemplates.Permissions(index) }));
            await Maintain(2001);
            plan = plan with { Template = "", Notice = ["标题", "仓库", "活跃", "攻城：暂未安排。", "日期"] };
            session.Knowledge = knowledge with { Guild = knowledge.Guild! with { Maintenance = plan } };
            check(!await Maintain(2002) && !stream.DataAvailable, "收到模板回执后未满一分钟继续维护");
            check(await Maintain(62000) && await Read() is C.Chat { Message: "@GUILDDAILY 2" }, "日常公告未用游戏线程保护命令");
            await Maintain(72001);
            check(events.Any(value => value.State == "维护暂停") && !await Maintain(122000) && !stream.DataAvailable, "未知维护回执仍重试或未提示");
            state.Apply(new S.GuildStatus { GuildName = "新行会", MyRankId = 0, MyOptions = (GuildRankOptions)255 });
            state.GuildMembersDirty = state.GuildNoticeDirty = false;
            state.GuildRanks.Add(new GuildRank { Index = 4, Options = GuildRankOptions.CanStoreItem, Members = [new GuildMember { Name = "离线成员" }] });
            check(!await Maintain(123000) && !stream.DataAvailable, "换会后执行旧会维护计划");
            plan = new("新行会", "", [], ["离线成员"]);
            session.Knowledge = knowledge with { Guild = knowledge.Guild! with { Maintenance = plan } };
            check(await Maintain(123001) && await Read() is C.Chat { Message: "@GUILDCLEAN 离线成员" }, "清理绕过服务端30天二次检查");
            profile.Guilds.Mode = "off";
            check(!await Maintain(200000) && !stream.DataAvailable, "关闭策略后继续自动维护");
        }
        finally { await session.Stop(); }
    }
}
