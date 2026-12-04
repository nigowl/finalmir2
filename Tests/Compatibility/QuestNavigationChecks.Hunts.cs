using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

internal static partial class QuestNavigationChecks
{
    public static void Hunts(Action<bool, string> check)
    {
        var world = Envir.Main; var maps = world.MapList; var quests = world.QuestInfoList; var npcs = world.NPCs; var objects = world.Objects;
        try
        {
            Map Map(int id)
            {
                var map = new Map(new MapInfo { Index = id, Title = "任务测试图" }) { Width = 16, Height = 16, Cells = new Cell[16, 16] };
                for (var y = 0; y < 16; y++) for (var x = 0; x < 16; x++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
                return map;
            }
            var origin = Map(1); var sparse = Map(2); var plentiful = Map(3);
            origin.Info.Movements = [new() { MapIndex = 2, Source = new(1, 1) }]; sparse.Info.Movements = [new() { MapIndex = 3, Source = new(2, 2) }];
            var monster = new MonsterInfo { Index = 1, Name = "任务怪" };
            var one = new MapRespawn(new() { MonsterIndex = 1, Count = 1, Location = new(4, 4), Spread = 200, Delay = 120 }) { Monster = monster, WalkableCells = [new(4, 4)] };
            var many = new MapRespawn(new() { MonsterIndex = 1, Count = 12, Location = new(5, 5), Spread = 40, Delay = 5 }) { Monster = monster, WalkableCells = [new(5, 5)] };
            sparse.Respawns = [one]; plentiful.Respawns = [many]; world.MapList = [origin, sparse, plentiful]; world.NPCs = [];
            var quest = new QuestInfo { Index = 9001 }; quest.KillTasks.Add(new() { Monster = monster, Count = 5 }); world.QuestInfoList = [quest];
            var player = new Player { Info = new CharacterInfo(), CurrentMap = origin }; player.Info.CurrentQuests = [new(quest.Index)];
            S.QuestNavigation Read()
            { player.ReadQuestNavigation(new() { QuestIndex = quest.Index }); return player.Packets.OfType<S.QuestNavigation>().Last(); }
            var target = Read().Targets.Single();
            check(target.MapIndex == 3 && target.Name.Contains("等待刷新") && target.NextLocation == new Point(1, 1), "任务仍选单只长刷新区或未标识刷新等待");
            var live = new MonsterObject(monster) { Respawn = many, CurrentMap = plentiful, CurrentLocation = new(10, 11) };
            world.Objects = new(); world.Objects.AddLast(live);
            target = Read().Targets.Single();
            check(target.Location == live.CurrentLocation && !target.Name.Contains("等待刷新"), "任务导航把刷新区中心误作真实活怪位置");
            plentiful.Info.NoFight = true;
            check(Read().Targets.Single().MapIndex == 2, "任务导航选择了禁止战斗地图"); plentiful.Info.NoFight = false;
            var item = new ItemInfo { Index = 123, Name = "任务牙" }; monster.Drops = [new DropInfo { Item = item, Chance = 1, QuestRequired = true }];
            quest.ItemTasks.Add(new() { Item = item, Count = 5 }); player.Info.CurrentQuests = [new(quest.Index)];
            plentiful.Info.NoDropMonster = true;
            check(Read().Targets.Single(target => target.Id == 101).MapIndex == 2, "收集任务导航选择禁止掉落地图");
            one.WalkableCells.Clear();
            check(!Read().Targets.Any(target => target.Id == 101), "收集任务选择无法实际刷出的阻挡区域");
        }
        finally { world.MapList = maps; world.QuestInfoList = quests; world.NPCs = npcs; world.Objects = objects; }
    }
}
