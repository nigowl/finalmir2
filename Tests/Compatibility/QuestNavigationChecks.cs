using System.Drawing;
using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

internal static partial class QuestNavigationChecks
{
    public static void Prepare(Mir2.Hosting.ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-heroes.", StringComparison.Ordinal)) throw new InvalidOperationException("任务坐标夹具仅允许隔离英雄版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World);
        using var storage = new Server.ConsoleHost.SqliteDatabaseStorage(paths.Database); Server.DatabaseStorage.Current = storage;
        var world = Envir.Main;
        if (!world.LoadDB()) throw new InvalidDataException("隔离世界读取失败。");
        world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts();
        var role = world.CharacterList.Single(role => role.Name == "TradeRight");
        var map = new MapInfo { Index = ++world.MapIndex, FileName = "3", Title = "比奇城" }; world.MapInfoList.Add(map);
        foreach (var other in world.MapInfoList) other.Movements.Clear();
        var npc = new NPCInfo { Index = ++world.NPCIndex, MapIndex = map.Index, Location = new(297, 612), Name = "铁匠李铁匠", FileName = "NativeQuestCoordinates" };
        world.NPCInfoList.Add(npc);
        File.WriteAllText(Path.Combine(Server.Settings.NPCPath, npc.FileName + ".txt"), "[@MAIN]\n#SAY\n任务坐标检查。\n[Quests]\n999\n");
        var quest = new QuestInfo { Index = 999, Name = "铁匠的第一次考验", FileName = "NativeQuestCoordinates", GotoMessage = "返回[297:612]处寻找铁匠李铁匠。" };
        File.WriteAllText(Path.Combine(Server.Settings.QuestPath, quest.FileName + ".txt"), "[@DESCRIPTION]\n隔离任务坐标检查。\n");
        world.QuestInfoList.Add(quest); world.QuestIndex = Math.Max(world.QuestIndex, quest.Index);
        role.CurrentQuests = [new(quest.Index) { StartDateTime = DateTime.UtcNow, EndDateTime = DateTime.UtcNow }];
        world.SaveDB(); world.SaveAccounts(); Server.DatabaseStorage.Current = null;
        Console.WriteLine("PASS isolated disconnected quest map fixture; hero and player assets retained.");
    }

    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet packet) => Packets.Add(packet);
        public override bool Teleport(Map map, Point point, bool effects = true, byte effectnumber = 0)
        { CurrentMap = map; CurrentLocation = point; return true; }
    }

    public static void Run(Action<bool, string> check)
    {
        var world = Envir.Main; var maps = world.MapList; var npcs = world.NPCs; var quests = world.QuestInfoList;
        try
        {
            Map Map(int index, string title)
            {
                var map = new Map(new MapInfo { Index = index, Title = title }) { Width = 8, Height = 8, Cells = new Cell[8, 8] };
                for (var y = 0; y < 8; y++) for (var x = 0; x < 8; x++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
                return map;
            }
            var local = Map(701, "管理图"); var remote = Map(702, "比奇城"); world.MapList = [local, remote];
            var npc = (NPCObject)RuntimeHelpers.GetUninitializedObject(typeof(NPCObject));
            typeof(MapObject).GetField("ObjectID")!.SetValue(npc, 1u);
            npc.Info = new NPCInfo { Name = "铁匠李铁匠", Location = new(3, 4), CanTeleportTo = true }; npc.Visible = true; npc.VisibleLog = [];
            npc.CurrentMap = remote; world.NPCs = [npc];
            world.QuestInfoList = [new QuestInfo { Index = 1, FinishNpcIndex = npc.ObjectID }];
            var player = new Player { Info = new CharacterInfo { Index = 7 }, Account = new AccountInfo { Gold = 123 }, CurrentMap = local };
            player.Info.CurrentQuests = [new(1) { EndDateTime = DateTime.UtcNow }];
            S.QuestNavigation Read(int id = 1)
            {
                player.ReadQuestNavigation(new() { QuestIndex = id, RequestId = 42 });
                return player.Packets.OfType<S.QuestNavigation>().Last();
            }
            var result = Read(); var target = result.Targets.Single();
            check(result.RequestId == 42 && result.OriginMap == 701 && target.MapTitle == "比奇城" && target.Location == npc.CurrentLocation && !target.Reachable,
                "不可达的本人任务没有保留地图/坐标，或获得可执行导航");
            check(Read(2).Targets.Count == 0, "未知任务泄露导航资料");
            var available = new QuestInfo { Index = 2, NpcIndex = npc.ObjectID, RequiredMinLevel = 1, RequiredMaxLevel = 45 };
            world.QuestInfoList.Add(available); npc.Quests = [available]; player.Info.Level = 20;
            check(Read(2).Targets.Single().NpcId == npc.ObjectID, "真实可接任务没有提供接取NPC位置");
            available.RequiredMinLevel = 21; check(Read(2).Targets.Count == 0, "不满足等级仍泄露可接NPC"); available.RequiredMinLevel = 1;
            npc.Quests.Clear(); check(Read(2).Targets.Count == 0, "没有发布该任务的NPC仍被列出"); npc.Quests.Add(available);
            npc.Visible = false; check(Read(2).Targets.Count == 0, "隐藏的可接任务NPC仍被列出"); npc.Visible = true;
            npc.Visible = false; check(Read().Targets.Count == 0, "全局隐藏NPC泄露导航资料"); npc.Visible = true;
            npc.Info.FlagNeeded = 900; check(Read().Targets.Count == 0, "不满足旗标条件的NPC泄露导航资料"); npc.Info.FlagNeeded = 0;
            npc.VisibleLog[7] = false; check(Read().Targets.Count > 0, "离开视野缓存错误隐藏远程NPC导航"); npc.VisibleLog.Clear();
            local.Info.Movements.Add(new MovementInfo { MapIndex = 702, Source = new(1, 2) });
            target = Read().Targets.Single();
            check(target.Reachable && target.NextLocation == new Point(1, 2) && target.TeleportLocation == target.Location && target.CanTeleport,
                "公开出口没有恢复原导航首步、安全传送落点或NPC传送许可");
            npc.Info.CanTeleportTo = false;
            check(!Read().Targets.Single().CanTeleport, "不可传送NPC被任务导航标记为可传送");
            npc.Info.CanTeleportTo = true;
            var freeQuestTeleport = Server.Settings.FreeQuestTeleport;
            try
            {
                Server.Settings.FreeQuestTeleport = true;
                player.NPCObjectID = npc.ObjectID; player.NPCPage = new NPCPage("[@MAIN]"); player.NPCSpeech.Add("旧对话");
                player.TradePartner = new Player(); player.ItemRentalPartner = new Player();
                player.Dead = true;
                player.TeleportToQuestTarget(new ClientPackets.QuestTeleportRequest { QuestIndex = 1, TargetId = 0, RequestId = 1 });
                var teleport = player.Packets.OfType<S.QuestTeleportResult>().Last();
                check(teleport.Success && player.CurrentMap == remote && player.NPCPage == null && player.NPCObjectID == 0 &&
                    !player.NPCSpeech.Any() && player.Packets.OfType<S.NPCResponse>().LastOrDefault()?.Page.Count == 0,
                    "死亡、NPC对话、交易或租赁状态仍阻止任务传送，或传送后遗留旧NPC会话");
            }
            finally
            {
                Server.Settings.FreeQuestTeleport = freeQuestTeleport;
                player.TradePartner = null; player.ItemRentalPartner = null;
                player.Dead = false;
            }
            player.CurrentMap = local;
            remote.Info.RequiredGroup = true;
            check(!Read().Targets.Single().Reachable, "地图资料放宽了原组队路线要求");
            check(player.Account.Gold == 123 && player.Info.CurrentQuests.Count == 1 && player.CompletedQuests.Count == 0 && player.Info.Inventory.All(item => item == null),
                "只读任务导航修改了资产或任务");
        }
        finally { world.MapList = maps; world.NPCs = npcs; world.QuestInfoList = quests; }
    }
}
