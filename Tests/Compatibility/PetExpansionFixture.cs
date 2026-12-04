using System.Text.Json;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class PetExpansionFixture
{
    public static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-pet-system.expansion.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离宠物扩充版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); Settings.Load(); Settings.MapPath = Path.Combine(paths.Assets, "maps");
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("隔离世界读取失败。");
            world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts(); world.Bounties = new(world); world.Bounties.Load();
            world.ReloadDrops(); Audit(paths, world);
            var role = world.CharacterList.Single(role => role.Name == "PetKeeper");
            if (world.MonsterInfoList.Any(monster => monster.Name == "碎片试炼鸡"))
            {
                var arena = Arena(world, role);
                var ids = world.MonsterInfoList.Where(monster => monster.Name is "碎片试炼鸡" or "骑乘试炼兽").Select(monster => monster.Index).ToHashSet();
                var spawns = world.MapInfoList.SelectMany(map => map.Respawns.Where(spawn => ids.Contains(spawn.MonsterIndex))).ToArray();
                foreach (var entry in world.MapInfoList) entry.Respawns.RemoveAll(spawn => ids.Contains(spawn.MonsterIndex));
                arena.Respawns.AddRange(spawns);
                foreach (var item in role.QuestInventory.Where(item => item?.Info?.Name is PetCompanions.PetFragment or PetCompanions.MountFragment))
                {
                    if (item.Count is not (9 or 10)) throw new Exception("夹具碎片已有未知进度，未重置。");
                    item.Count = 9;
                }
                world.SaveDB(); world.SaveAccounts(); Console.WriteLine("PASS isolated arena repair: test guards excluded, initial nine-fragment samples restored; gold, pets and unrelated assets retained."); return;
            }
            role.AccountInfo.Gold = checked(role.AccountInfo.Gold + 10000000);
            foreach (var name in new[] { PetCompanions.PetFragment, PetCompanions.MountFragment })
            {
                if (role.Inventory.Concat(role.QuestInventory).Any(item => item?.Info?.Name == name)) throw new InvalidDataException("夹具碎片已存在，未重复添加。");
                var slot = Array.FindIndex(role.QuestInventory, item => item == null);
                var item = world.CreateFreshItem(world.ItemInfoList.Single(item => item.Name == name)); item.Count = 9; role.QuestInventory[slot] = item;
            }
            var mapInfo = Arena(world, role);
            var map = new Map(mapInfo); if (!map.Load()) throw new InvalidDataException("测试地图缺失。");
            var location = map.WalkableCells.First(point => Functions.MaxDistance(point, role.CurrentLocation) == 1 && world.NPCInfoList.All(npc => npc.MapIndex != mapInfo.Index || npc.Location != point) && mapInfo.Movements.All(exit => exit.Source != point));
            var monster = new MonsterInfo { Index = ++world.MonsterIndex, Name = "碎片试炼鸡", AI = 9, Image = Monster.Hen, Level = 1, Experience = 1,
                MoveSpeed = 500, AttackSpeed = 1000, ViewRange = 0, DropPath = "Companions/FragmentTrial", Stats = new Stats { [Stat.HP] = 1 } };
            world.MonsterInfoList.Add(monster);
            mapInfo.Respawns.Add(new RespawnInfo { MonsterIndex = monster.Index, RespawnIndex = ++world.RespawnIndex, Location = location, Count = 1, Delay = 600 });
            AssetCatalog.AtomicText(ProjectPaths.SafePath(paths.World, "Envir/Drops/Companions/FragmentTrial.txt"), "100% 宠物碎片\n100% 坐骑碎片\n");
            var direction = Enum.GetValues<MirDirection>().First(direction => (int)direction < 8 && Enumerable.Range(1, 4).All(step =>
                map.ValidPoint(Functions.PointMove(role.CurrentLocation, direction, step)) && world.NPCInfoList.All(npc => npc.MapIndex != mapInfo.Index || npc.Location != Functions.PointMove(role.CurrentLocation, direction, step))));
            var ridingTrial = new MonsterInfo { Index = ++world.MonsterIndex, Name = "骑乘试炼兽", AI = 0, Image = Monster.Scarecrow, Level = 1, Experience = 1,
                MoveSpeed = 500, AttackSpeed = 1000, ViewRange = 0, DropPath = "Companions/RidingTrial", Stats = new Stats { [Stat.HP] = 80 } };
            world.MonsterInfoList.Add(ridingTrial);
            mapInfo.Respawns.Add(new RespawnInfo { MonsterIndex = ridingTrial.Index, RespawnIndex = ++world.RespawnIndex, Location = Functions.PointMove(role.CurrentLocation, direction, 4), Count = 1, Delay = 600 });
            AssetCatalog.AtomicText(ProjectPaths.SafePath(paths.World, "Envir/Drops/Companions/RidingTrial.txt"), "");
            world.SaveDB(); world.SaveAccounts();
            Console.WriteLine("PASS isolated original-drop audit and keeper fixture: nine fragments each, original assets retained, one 100% harvest-animal drop and mounted pursuit target.");
        }
        finally { DatabaseStorage.Current = null; }
    }

    private static MapInfo Arena(Envir world, CharacterInfo role)
    {
        var arena = world.MapInfoList.SingleOrDefault(map => map.Title == "宠物骑战试炼");
        if (arena == null)
        {
            var town = world.MapInfoList.Single(map => map.FileName == "3");
            arena = new MapInfo { Index = ++world.MapIndex, FileName = town.FileName, Title = "宠物骑战试炼", Light = town.Light, MiniMap = town.MiniMap, BigMap = town.BigMap };
            world.MapInfoList.Add(arena);
        }
        foreach (var npc in world.NPCInfoList.Where(npc => npc.FileName is PetCompanions.PetScript or PetCompanions.MountScript)) npc.MapIndex = arena.Index;
        role.CurrentMapIndex = role.BindMapIndex = arena.Index;
        return arena;
    }

    private static void Audit(ProjectPaths paths, Envir world)
    {
        var wrapped = world.MonsterInfoList.Where(monster => monster.DropPath.StartsWith("Companions/Fragments/", StringComparison.Ordinal)).ToArray();
        if (wrapped.Length <= world.MonsterInfoList.Count / 2 || wrapped.Any(monster => monster.AI == 64 || monster.Experience == 0)) throw new Exception("碎片未覆盖大部分正常怪物，或包含宠物/无经验对象。");
        var preserved = 0;
        foreach (var monster in wrapped)
        {
            foreach (var name in new[] { PetCompanions.PetFragment, PetCompanions.MountFragment })
            {
                var drop = monster.Drops.Single(drop => drop.Item?.Name == name);
                if (drop.QuestRequired || drop.GroupedDrop != null || drop.Count != 1 || drop.BaseProbability != PetCompanions.FragmentDropPercent(monster.Level) / 100m) throw new Exception("实际引擎碎片概率/数量错误。");
            }
            var file = ProjectPaths.SafePath(paths.World, "Envir/Drops/" + monster.DropPath + ".txt");
            var include = File.ReadAllLines(file).SingleOrDefault(line => line.StartsWith("#INSERT [", StringComparison.Ordinal));
            var original = new List<DropInfo>();
            if (include != null) DropInfo.Load(original, monster.Name, ProjectPaths.SafePath(paths.World, "Envir/Drops/" + include[9..^1]), 0, true);
            var actual = monster.Drops.Where(drop => drop.Item?.Name != PetCompanions.PetFragment && drop.Item?.Name != PetCompanions.MountFragment);
            if (!original.Select(DropComposition.Line).Order(StringComparer.Ordinal).SequenceEqual(actual.Select(DropComposition.Line).Order(StringComparer.Ordinal))) throw new Exception("原掉落结算被改变：" + monster.Name);
            preserved += original.Count;
        }
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(paths.Data)!, "expansion-drop-audit.json"), JsonSerializer.Serialize(new { Monsters = wrapped.Length, PreservedOriginalRules = preserved,
            Rates = wrapped.GroupBy(monster => monster.Level).OrderBy(group => group.Key).Select(group => new { Level = group.Key, Percent = PetCompanions.FragmentDropPercent(group.Key), Monsters = group.Count() }) }));
        Console.WriteLine($"PASS {wrapped.Length} real monster drop tables, {preserved} original root/group rules unchanged, independent level-scaled fragments.");
    }
}
