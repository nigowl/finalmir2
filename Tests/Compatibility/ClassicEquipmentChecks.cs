using Server.ConsoleHost;
using Server.MirEnvir;

internal static class ClassicEquipmentChecks
{
    public static void Run(Action<bool, string> check)
    {
        var manifest = ClassicEquipmentRevision.ReadPlan();
        check(manifest.Length > 400 && manifest.All(p => p.Before.Length == 64 && p.After.Length == 64 && p.Before != p.After) &&
            manifest.Select(p => p.Id).Distinct().Count() == manifest.Length, "离线清单缺少逐件指纹或包含重复编号");
        var sword = new ItemInfo { Index = 1, Name = "检查刀", Type = ItemType.Weapon, Price = 123, Image = 57, Shape = 29, Durability = 33000 };
        sword.Stats[Stat.MinDC] = 5; sword.Stats[Stat.MaxDC] = 40;
        var expected = new ItemInfo { Index = 1, Name = sword.Name, Type = sword.Type, Price = sword.Price, Image = sword.Image,
            Shape = sword.Shape, Durability = sword.Durability };
        expected.Stats[Stat.MinDC] = 5; expected.Stats[Stat.MaxDC] = 35;
        var patch = new EquipmentRevision { Id = 1, Name = sword.Name, Before = ClassicEquipmentRevision.Hash(sword),
            After = ClassicEquipmentRevision.Hash(expected), Stats = new() { [Stat.MinDC] = 5, [Stat.MaxDC] = 35 } };
        var asset = new UserItem(sword) { UniqueID = 654321, CurrentDura = 12345, MaxDura = 33000, Count = 1 };
        asset.AddedStats[Stat.MaxDC] = 2;
        var plan = ClassicEquipmentRevision.Prepare([sword], [patch]);
        check(plan.Count == 1 && sword.Stats[Stat.MaxDC] == 40 && plan[0].After.Stats[Stat.MaxDC] == 35, "预检提前改动原定义");
        check(plan[0].After.Price == 123 && plan[0].After.Image == 57 && plan[0].After.Shape == 29, "修正覆盖价格或原资源索引");
        void Reject(ItemInfo[] items, EquipmentRevision[] patches)
        {
            var hash = ClassicEquipmentRevision.Hash(sword);
            try { ClassicEquipmentRevision.Prepare(items, patches); throw new Exception("接受无效装备迁移"); }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException)
            { check(ClassicEquipmentRevision.Hash(sword) == hash, "预检失败留下部分修改"); }
        }
        Reject([sword], [patch, patch]); Reject([], [patch]); Reject([sword], [patch with { Name = "其他刀" }]);
        Reject([sword], [patch with { Before = "stale" }]); Reject([sword], [patch with { After = "corrupt" }]);
        Reject([sword], [patch with { Stats = new() { [(Stat)254] = 1 } }]);
        Reject([sword], [patch with { RequiredClass = (RequiredClass)0 }]);
        Reject([sword], [patch with { Id = 2 }]); Reject([sword], []);
        patch.ApplyTo(sword);
        check(ClassicEquipmentRevision.Prepare([sword], [patch]).Count == 0, "重复安装重写已修正装备");
        check(asset.Info == sword && asset.UniqueID == 654321 && asset.CurrentDura == 12345 && asset.MaxDura == 33000 &&
            asset.AddedStats[Stat.MaxDC] == 2 && asset.Count == 1, "基础属性修正改写已有资产");
        sword.Price++;
        Reject([sword], [patch]);
        var reverse = new ItemInfo { Index = 2, Name = "反向区间检查", Type = ItemType.Necklace };
        reverse.Stats[Stat.MinDC] = 1;
        check(manifest.All(p => p.Id != 536) && reverse.Stats[Stat.MaxDC] == 0, "把经典反向区间当成全局错误");
        check(manifest.Single(p => p.Id == 1488).Stats[Stat.MaxDC] == 8 && !manifest.Single(p => p.Id == 1488).Stats.ContainsKey(Stat.MP), "昆仑异常属性未修正");
        check(manifest.Single(p => p.Id == 1419).Stats.ContainsKey(Stat.MaxMC) && !manifest.Single(p => p.Id == 1419).Stats.ContainsKey(Stat.MaxSC), "法师武器仍错误使用道术");
        check(new[] { 1536, 1537, 1553 }.All(id => manifest.Single(p => p.Id == id).RequiredAmount == 60), "高级装备仍无等级门槛");
        check(new[] { 464, 470, 522, 528, 581, 587 }.All(id => manifest.All(p => p.Id != id)), "职业空模板被误补属性/耐久");
        check(manifest.Single(p => p.Id == 1409).ClassBased == true && manifest.Single(p => p.Id == 1569).ClassBased == true, "缺失的职业模板标志未修正");
        check(manifest.Single(p => p.Id == 591).RequiredClass == RequiredClass.Assassin && manifest.Single(p => p.Id == 592).RequiredClass == RequiredClass.Archer,
            "龙坠两个职业款仍无法按职业找到");
        CheckVariants(check);
        check(ClassicEquipmentRevision.ReplaceItemBlock([9, 1, 2, 3, 8], [1, 2, 3], [4, 5]).SequenceEqual(new byte[] { 9, 4, 5, 8 }), "物品段替换改动世界其他字节");
        foreach (var (original, block) in new[] { (new byte[] { 1, 2, 1, 2 }, new byte[] { 1, 2 }), (new byte[] { 1, 2 }, new byte[] { 3 }), (new byte[] { 1 }, Array.Empty<byte>()) })
        {
            try { ClassicEquipmentRevision.ReplaceItemBlock(original, block, [4]); throw new Exception("接受不唯一/未知的物品段"); }
            catch (InvalidDataException) { check(true, "物品段不唯一或缺失时拒绝"); }
        }
        CheckSets(check);
    }

    private static void CheckVariants(Action<bool, string> check)
    {
        foreach (var (commonName, variantName) in new[] { ("不稳定 珍珠(+9)", "不稳定珍珠(+9)1"),
                     ("昆仑天书(寶)", "昆仑天书(寶物)1"), ("昆仑天书(聖)", "昆仑天书(聖物)1"),
                     ("昆仑天书(神)", "昆仑天书(神物)1"), ("昆仑双花(寶)", "昆仑双花(寶物)1") })
        {
            var common = new ItemInfo { Name = commonName, ClassBased = true, Type = ItemType.Boots };
            var variant = new ItemInfo { Name = variantName, ClassBased = true, RequiredClass = RequiredClass.Warrior, RequiredAmount = 30, Type = ItemType.Boots };
            check(Functions.GetRealItem(common, 40, MirClass.Warrior, [common, variant]) == variant &&
                Functions.GetRealItem(common, 40, MirClass.Wizard, [common, variant]) == common && common.Name == commonName && variant.Name == variantName,
                "中文变体无法解析或误改原内部名称");
            common.LevelBased = true;
            check(Functions.GetRealItem(common, 40, MirClass.Warrior, [common, variant]) == variant &&
                Functions.GetRealItem(common, 20, MirClass.Warrior, [common, variant]) == common, "职业成长变体绕过等级限制");
        }
        var commonBlade = new ItemInfo { Name = "坚韧华剑", Type = ItemType.Weapon, Shape = 100, Image = 2259, RequiredClass = RequiredClass.Assassin, Grade = ItemGrade.Common };
        var plainBlade = new ItemInfo { Name = commonBlade.Name, Type = commonBlade.Type, Shape = commonBlade.Shape, Image = commonBlade.Image, RequiredClass = commonBlade.RequiredClass };
        check(commonBlade.FriendlyName == "坚韧柳叶刃" && plainBlade.FriendlyName == "素铁华剑", "精确命名覆盖了同外观不同品阶的独立装备");
    }

    private static void CheckSets(Action<bool, string> check)
    {
        var world = Envir.Main; var old = world.ItemInfoList.ToArray();
        try
        {
            world.ItemInfoList.Clear();
            var definitions = new[] { (1, "泰坦戒指", ItemType.Ring), (2, "三眼手镯", ItemType.Bracelet),
                (3, "灵魂泉手镯", ItemType.Bracelet), (4, "灵魂项链", ItemType.Necklace), (5, "龙纹剑", ItemType.Weapon),
                (6, "铂金戒指", ItemType.Ring), (7, "珍珠项链", ItemType.Necklace), (8, "无极棍", ItemType.Weapon),
                (9, "龙戒指", ItemType.Ring), (10, "死亡护手", ItemType.Bracelet), (11, "蓝玉项链", ItemType.Necklace),
                (12, "紫水晶项链", ItemType.Necklace), (13, "紫罗兰戒指", ItemType.Ring), (14, "龙手镯", ItemType.Bracelet),
                (15, "金色王冠", ItemType.Helmet) };
            world.ItemInfoList.AddRange(definitions.Select(d => new ItemInfo { Index = d.Item1, Name = d.Item2, Type = d.Item3 }));
            world.ItemInfoList.Single(i => i.Index == 11).Image = 246;
            var sets = EquipmentSetDiscovery.Read(world);
            check(sets.Single(s => s.Name == "祖玛·道士").Items.Order().SequenceEqual(new[] { 1, 2, 4, 5 }), "祖玛道士候选仍包含沃玛部件");
            check(sets.Single(s => s.Name == "沃玛·道士").Items.Order().SequenceEqual(new[] { 3, 6, 7 }), "沃玛道士候选仍使用三眼手镯");
            check(sets.Single(s => s.Name == "沃玛·战士").Items.Contains(11) && !sets.Single(s => s.Name == "沃玛·战士").Items.Contains(12), "沃玛战士候选项链未修正");
            check(!sets.Single(s => s.Name == "祖玛·法师").Items.Contains(15), "祖玛法师候选仍包含海外王冠");
        }
        finally { world.ItemInfoList.Clear(); world.ItemInfoList.AddRange(old); }
    }
}
