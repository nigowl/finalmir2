using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class ItemServiceFixture
{
    public static void PrepareEquipmentSlots(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-heroes.presentation.services.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离装备双槽夹具。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        Directory.SetCurrentDirectory(paths.World);
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("装备双槽夹具读取失败。"); world.LoadAccounts();
            var role = world.CharacterList.Single(role => role.Name == "TradeRight");
            foreach (var (type, name, count, classes) in new[] {
                (ItemType.Ring, "轮换试炼戒", 5, (RequiredClass)31), (ItemType.Bracelet, "轮换试炼镯", 5, (RequiredClass)31),
                (ItemType.Ring, "轮换拒绝试炼戒", 1, RequiredClass.Assassin) })
            {
                if (world.ItemInfoList.Any(item => item.Name == name)) throw new InvalidOperationException("双槽夹具已安装，不能重复造物。");
                var model = world.ItemInfoList.First(item => item.Type == type);
                var info = new ItemInfo { Index = ++world.ItemIndex, Name = name, Type = type, Shape = model.Shape, Image = model.Image,
                    Durability = 10000, RequiredClass = classes, RequiredGender = RequiredGender.Male | RequiredGender.Female };
                world.ItemInfoList.Add(info);
                for (var i = 0; i < count; i++)
                {
                    var slot = Array.FindIndex(role.Inventory, 6, item => item == null);
                    if (slot < 0) throw new InvalidOperationException("隔离装备双槽夹具背包不足。");
                    role.Inventory[slot] = world.CreateFreshItem(info);
                }
            }
            world.SaveDB(); world.SaveAccounts(); Console.WriteLine("PASS 隔离双戒/双镯轮换及职业拒绝夹具。");
        }
        finally { DatabaseStorage.Current = null; }
    }

    public static void Prepare(ProjectPaths paths, bool presentation = false)
    {
        if (!paths.Data.Contains("/mir2-heroes.presentation.services.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离物品服务夹具。");
        WindowPolishFixture.Prepare(paths);
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        Directory.SetCurrentDirectory(paths.World);
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("物品服务夹具读取失败。"); world.LoadAccounts(); world.LoadGuilds();
            var role = world.CharacterList.Single(role => role.Name == "TradeRight"); var at = role.CurrentLocation;
            var map = world.MapInfoList.Single(map => map.Index == role.CurrentMapIndex);
            role.AccountInfo.Gold = 1000000;
            var model = role.Inventory[8].Info;
            ItemInfo Definition(string name, ItemType type)
            {
                var info = new ItemInfo { Index = ++world.ItemIndex, Name = name, Type = type, Image = model.Image, Shape = model.Shape,
                    Durability = 10000, Price = 10000, RequiredAmount = 1, RequiredClass = (RequiredClass)31,
                    RequiredGender = RequiredGender.Male | RequiredGender.Female, Stats = new Stats { [Stat.MinDC] = 1, [Stat.MaxDC] = 3 } };
                world.ItemInfoList.Add(info); return info;
            }
            UserItem Item(ItemInfo info) => world.CreateFreshItem(info);
            for (var i = 19; i <= 22; i++) { role.Inventory[i] = Item(model); role.Inventory[i].Identified = false; role.Inventory[i].EquipmentQuality = (EquipmentGrade)(i - 18); }
            role.Inventory[23] = Item(Definition("升级试炼长剑", ItemType.Weapon));
            role.Inventory[24] = Item(Definition("升级试炼铜戒", ItemType.Ring));
            for (var i = 25; i <= 29; i++) role.Inventory[i] = Item(Definition("服务试炼剑" + i, ItemType.Weapon));
            role.Inventory[26].AddedStats[Stat.MaxDC] = 3;
            var ore = Definition("升级试炼矿", ItemType.Ore); ore.StackSize = 999;
            role.QuestInventory[0] = Item(ore); role.QuestInventory[0].Count = 3;
            var heavy = Definition("负重试炼铁剑", ItemType.Weapon); heavy.Weight = 255;
            for (var i = 40; i < 50; i++) role.Inventory[i] = Item(heavy);
            var home = world.ItemInfoList.SingleOrDefault(item => item.Name == "回城卷轴" && item.Type == ItemType.Scroll && item.Shape == 1);
            if (home == null) { home = new ItemInfo { Index = ++world.ItemIndex, Name = "回城卷轴", Type = ItemType.Scroll, Shape = 1, StackSize = 999, Weight = 100 }; world.ItemInfoList.Add(home); }
            world.NPCInfoList.Add(new NPCInfo { Index = ++world.NPCIndex, MapIndex = map.Index, Location = new(at.X - 1, at.Y), Name = "玄鉴试炼师", FileName = "ServiceFixture", Image = 0 });
            var land = new System.Drawing.Point(at.X - 2, at.Y + 2); map.SafeZones.Add(new SafeZoneInfo { Info = map, Location = land, Size = 0 });
            world.NPCInfoList.Add(new NPCInfo { Index = ++world.NPCIndex, MapIndex = map.Index, Location = new(at.X, at.Y + 1), Name = "试炼驿使", FileName = "CityTravel/ServiceFixture", Image = 0 });
            Directory.CreateDirectory("Envir/NPCs/CityTravel");
            File.WriteAllText("Envir/NPCs/ServiceFixture.txt", "[@MAIN]\n#SAY\n请选择物品服务。\n<装备鉴定/@APPRAISE> <普通修理/@REPAIR> <特殊修理/@SREPAIR>\n<装备升级/@REFINE> <取回装备/@REFINECOLLECT> <升级检验/@REFINECHECK>\n<装备觉醒/@AWAKENING> <觉醒降级/@DOWNGRADE> <装备分解/@DISASSEMBLE>\n<属性重置/@RESET> <更换婚戒/@REPLACEWEDDINGRING> <出售物品/@SELL>\n");
            File.WriteAllText("Envir/NPCs/CityTravel/ServiceFixture.txt", $"[@MAIN]\n#SAY\n<测试传送/@GO>\n[@GO]\n#ACT\nCITYTRAVEL {map.Index} {land.X} {land.Y} SAFE 0\n");
            File.WriteAllText("Configs/RefineSystem.ini", "[Config]\nTime=0\nBaseChance=100\nCritChance=0\nRefineCost=125\n[Ore]\nOreName=升级试炼矿\n");
            if (presentation)
            {
                role.Inventory[0] = Item(role.Inventory[9].Info);
                world.MonsterInfoList.Single(monster => monster.Name == "掉落试炼兽").Stats[Stat.HP] = 1;
                for (var i = 30; i <= 35; i++)
                {
                    var item = Item(model); item.EquipmentQuality = (EquipmentGrade)(i == 35 ? 5 : i - 29);
                    item.Identified = i != 35; if (item.Identified) item.AddedStats.Add(EquipmentAppraisal.Bonuses(item));
                    role.Inventory[i] = item;
                }
                for (var i = 40; i < 50; i++) role.Inventory[i] = null;
            }
            world.SaveDB(); world.SaveAccounts();
            Console.WriteLine("PASS 隔离物品服务夹具：实际NPC、单件/全部鉴定、升级材料、超重传送和英雄。");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
