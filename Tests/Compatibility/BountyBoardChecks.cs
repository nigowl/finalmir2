using System.Reflection;
using Crystal.Native;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

internal static class BountyBoardChecks
{
    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet packet) => Packets.Add(packet);
        public override void ReceiveChat(string text, ChatType type) => Packets.Add(new S.Chat { Message = text, Type = type });
    }
    private sealed class Storage : DatabaseStorage
    {
        public readonly Dictionary<string, byte[]> Data = [];
        public override bool Contains(string name) => Data.ContainsKey(name);
        public override Stream Read(string name) => new MemoryStream(Data[name]);
        public override void Write(string name, byte[] data) => Data[name] = data;
        public override void Remove(string name) => Data.Remove(name);
        public override string[] List(string directory, string pattern) => [];
    }

    public static void Run(Action<bool, string> check)
    {
        var world = Envir.Main; var original = (world.QuestInfoList, world.Players, world.Bounties, DatabaseStorage.Current);
        var storage = new Storage();
        try
        {
            DatabaseStorage.Current = storage; world.QuestInfoList = []; world.Players = [];
            var monster = new MonsterInfo { Index = 901, Name = "悬赏测试怪" };
            for (var tier = 0; tier < 3; tier++)
            for (var i = 0; i < new[] { 9, 6, 5 }[tier]; i++)
                world.QuestInfoList.Add(new QuestInfo { Index = world.QuestInfoList.Count + 1, Name = "测试" + i, NpcIndex = 123,
                    Type = QuestType.Repeatable, Group = TownBounty.Prefix + TownBounty.Difficulties[tier], RequiredMinLevel = 1,
                    RequiredMaxLevel = 100, TimeLimitInSeconds = TownBounty.LifetimeSeconds, KillTasks = [new QuestKillTask { Monster = monster, Count = 1 }] });
            var board = world.Bounties = new TownBountyBoard(world); board.Load();
            check(board.Offers.Count == 10 && board.Offers.Select(offer => offer.Serial).Distinct().Count() == 10, "初始悬赏不是10张独立编号");
            for (var i = 0; i < 3; i++)
                check(board.Offers.Count(offer => world.QuestInfoList.Single(quest => quest.Index == offer.QuestIndex).Group == TownBounty.Prefix + TownBounty.Difficulties[i]) == TownBounty.OfferCounts[i], "悬赏三档数量错误");
            var player = new Player { Info = new CharacterInfo { Index = 1, Level = 50, Name = "悬赏甲" }, Account = new AccountInfo { Gold = 123 }, BountyBoardSubscribed = true };
            var other = new Player { Info = new CharacterInfo { Index = 2, Level = 50, Name = "悬赏乙" }, Account = new AccountInfo(), BountyBoardSubscribed = true };
            world.Players = [player, other];
            var offer = board.Offers[0]; var quest = world.QuestInfoList.Single(quest => quest.Index == offer.QuestIndex);
            check(quest.CanAccept(player) && board.CheckOffer(player, quest, offer.Serial), "真实可接悬赏被拒绝");
            check(!board.CheckOffer(other, quest, offer.Serial + 1000), "伪造编号可以接取悬赏");
            board.Claim(quest.Index, offer.Serial);
            var progress = new QuestProgressInfo(quest.Index) { StartDateTime = world.Now };
            player.CurrentQuests.Add(progress);
            check(board.Offers.Count == 10 && board.Offers.All(current => current.Serial != offer.Serial && current.QuestIndex != quest.Index), "接取后没有立即随机补位或立即重复同一目标");
            check(!board.CheckOffer(other, quest, offer.Serial) && !other.CurrentQuests.Any(), "旧榜单可被第二名玩家重复领取");
            var next = board.Offers[0]; var nextQuest = world.QuestInfoList.Single(quest => quest.Index == next.QuestIndex);
            check(!nextQuest.CanAccept(player) && !board.CheckOffer(player, nextQuest, next.Serial), "同一玩家可以接取两张悬赏");
            board.Broadcast();
            check(player.Packets.OfType<S.BountyBoardState>().Last().ActiveQuest == quest.Index && other.Packets.OfType<S.BountyBoardState>().Last().ActiveQuest == 0, "榜单泄露其他角色的悬赏或未广播补位");
            storage.Write(TownBountyBoard.SnapshotPath, board.Save()); var saved = board.Offers.ToArray();
            board.Claim(next.QuestIndex, next.Serial); var restored = new TownBountyBoard(world); restored.Load();
            check(restored.Offers.SequenceEqual(saved), "重启后榜单重抽或编号改变"); world.Bounties = restored;
            check(TownBounty.Deadline(progress.StartDateTime) == world.Now.AddHours(24), "期限不是接取后24小时");
            progress.StartDateTime = world.Now.AddHours(-24).AddTicks(1); restored.Expire(player);
            check(player.CurrentQuests.Contains(progress), "未到24小时提前失效");
            progress.StartDateTime = world.Now.AddHours(-24); progress.EndDateTime = world.Now.AddHours(-1);
            restored.Expire(player);
            check(!player.CurrentQuests.Any() && player.Account.Gold == 123, "超时已击杀未交付任务没有失效或改变了资产");
            var old = progress; var current = new QuestProgressInfo(quest.Index) { StartDateTime = world.Now }; player.CurrentQuests.Add(current);
            typeof(PlayerObject).GetMethod("CompleteQuest", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(player,
                [new List<object> { old, QuestAction.TimeExpired, true }]);
            check(player.CurrentQuests.Contains(current), "上一轮计时器取消了新接取的同类任务");
            Client(check, restored, quest, current);
            player.CurrentQuests.Clear();
            world.QuestInfoList.Add(new QuestInfo { Index = 142, FileName = "MongchonProvince/MudWall/Board/1" });
            player.CurrentQuests.Add(new QuestProgressInfo(142) { StartDateTime = world.Now });
            check(!nextQuest.CanAccept(player), "旧野猪牙在途任务没有占用悬赏名额");
            restored.Send(player);
            check(player.Packets.OfType<S.BountyBoardState>().Last() is { ActiveQuest: 142, DeadlineUtcTicks: 0 }, "旧在途任务被追溯加上24小时时限");
            player.AbandonQuest(142);
            check(player.Packets.OfType<S.BountyBoardState>().Last().ActiveQuest == 0, "交付或放弃旧任务后没有释放名额");
            storage.Data[TownBountyBoard.SnapshotPath][0] = 99;
            var rejected = false; try { restored.Load(); } catch (InvalidDataException) { rejected = true; }
            check(rejected, "未知存档格式被自动重置");
            Protocol(check);
        }
        finally { (world.QuestInfoList, world.Players, world.Bounties, DatabaseStorage.Current) = original; }
    }

    private static void Client(Action<bool, string> check, TownBountyBoard board, QuestInfo quest, QuestProgressInfo progress)
    {
        var client = new GameState(); client.Apply(new S.UserInformation { ObjectID = 1, Level = 50, Equipment = new UserItem[14], Inventory = [], QuestInventory = [] });
        foreach (var info in Envir.Main.QuestInfoList) client.Apply(new S.NewQuestInfo { Info = info.CreateClientQuestInfo() });
        var state = new S.BountyBoardState { Offers = board.Offers.ToArray() }; client.Apply(state);
        check(client.QuestsAt(123).Count() == 10 && client.QuestDefinitions.Values.Count(client.CanAcceptQuest) == 10, "客户端未显示10张可接悬赏");
        client.Apply(new S.ChangeQuest { QuestState = QuestState.Add, Quest = progress.CreateClientQuestProgress() });
        state.ActiveQuest = quest.Index; state.DeadlineUtcTicks = TownBounty.Deadline(progress.StartDateTime).Ticks; client.Apply(state);
        check(!client.QuestDefinitions.Values.Any(client.CanAcceptQuest) && client.QuestsAt(123).Count() >= 10, "接取后未锁住其他悬赏或隐藏整个榜单");
        check(client.BountyText(quest.CreateClientQuestInfo()).Contains("截止") && client.BountyText(quest.CreateClientQuestInfo()).Contains("24小时"), "任务详情没有显示交付期限");
        client.Apply(new S.LogOutSuccess()); check(client.BountyBoard == null && client.Quests.Count == 0, "换角泄露上一角色悬赏");
    }

    private static void Protocol(Action<bool, string> check)
    {
        var server = Packet.IsServer;
        try
        {
            Packet.IsServer = true;
            check(Packet.ReceivePacket(new C.BountyBoardRequest().GetPacketBytes().ToArray(), out _) is C.BountyBoardRequest, "悬赏能力请求未注册");
            var accept = (C.AcceptBounty)Packet.ReceivePacket(new C.AcceptBounty { Serial = long.MaxValue, QuestIndex = 123 }.GetPacketBytes().ToArray(), out _);
            check(accept.Serial == long.MaxValue && accept.QuestIndex == 123, "悬赏独占编号往返丢失");
            Packet.IsServer = false;
            var board = (S.BountyBoardState)Packet.ReceivePacket(new S.BountyBoardState { Offers = [new(99, 123)], ActiveQuest = 1, DeadlineUtcTicks = 12345 }.GetPacketBytes().ToArray(), out _);
            check(board.Offers.Single() == new BountyOffer(99, 123) && board.DeadlineUtcTicks == 12345 && board.ActiveQuest == 1, "悬赏榜单/期限往返丢字段");
            check((int)ClientPacketIds.BountyBoardRequest > (int)ClientPacketIds.GuildRallyResponse && (int)ServerPacketIds.BountyBoardState > (int)ServerPacketIds.GuildRallyInvitation, "悬赏协议没有末尾追加");
        }
        finally { Packet.IsServer = server; }
    }
}
