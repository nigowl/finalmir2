using System.Text.Json;
using Crystal.Native;

internal static class ItemNameChecks
{
    public static void Run(Action<bool, string> check)
    {
        var power = new ItemInfo { Index = 1, Name = "炼狱", Type = ItemType.Weapon, Shape = 14, Image = 40 };
        var great = new ItemInfo { Index = 2, Name = "巨斧", Type = ItemType.Weapon, Shape = 16, Image = 41 };
        check(power.FriendlyName == "修罗" && great.FriendlyName == "炼狱" && power.Name == "炼狱" && great.Name == "巨斧", "经典名称校正错误或改写内部名称");
        check(new ItemInfo { Name = "炼狱", Type = ItemType.Weapon, Shape = 16, Image = 41 }.FriendlyName == "炼狱", "仅按中文词替换误改其他版本的正确名称");
        foreach (var (source, expected) in new[] { ("PurifierSword", "凝霜"), ("Trident", "海魂"), ("MageStaff", "魔杖"),
            ("SerpentSword", "银蛇"), ("BloodStealerSword", "血饮"), ("PickAxe", "鹤嘴锄"), ("DemonicBells", "恶魔铃铛") })
            check(new ItemInfo { Name = source }.FriendlyName == expected, "经典物品名称不符：" + source);
        var family = new List<ItemInfo> { new() { Name = "圣灵刀", Type = ItemType.Weapon, Shape = 13, Image = 54, ClassBased = true } };
        foreach (var role in Enum.GetValues<MirClass>()) family.Add(new() { Name = "圣灵刀" + ((int)role + 1),
            Type = ItemType.Weapon, Shape = role == MirClass.Assassin ? (short)102 : role == MirClass.Archer ? (short)207 : (short)13,
            Image = role == MirClass.Assassin ? (ushort)2251 : role == MirClass.Archer ? (ushort)3397 : (ushort)54,
            ClassBased = true, RequiredClass = (RequiredClass)(1 << (int)role) });
        check(family.Select(item => item.FriendlyName).Distinct().Count() == 6 && family[4].FriendlyName == "祈祷双刃" &&
            family[5].FriendlyName == "祈祷长弓", "六职业变体未区分职业或武器类型");
        foreach (var role in Enum.GetValues<MirClass>())
            check(Functions.GetRealItem(family[0], 50, role, family) == family[(int)role + 1], "显示名改变破坏原职业变体匹配");
        foreach (var (raw, expected, shape, image) in new[] {
            ("屠龙", "屠龙", 29, 57), ("巨斧", "炼狱", 16, 41), ("龙法杖", "嗜魂法杖", 30, 58),
            ("战神圣灵刀", "怒斩", 26, 69), ("魔法镰刀", "龙牙", 27, 70), ("石竹扇", "逍遥扇", 28, 71),
            ("战神神剑", "开天", 32, 72), ("巫术刀", "镇天", 33, 73), ("倚天剑", "玄天", 34, 74) })
            check(new ItemInfo { Name = raw, Type = ItemType.Weapon, Shape = (short)shape, Image = (ushort)image }.FriendlyName == expected,
                "经典武器遗漏：" + expected);
        check(new ItemInfo { Name = "圣灵头盔", Type = ItemType.Helmet, Image = 110 }.FriendlyName == "祈祷头盔" &&
            new ItemInfo { Name = "圣灵项链", Type = ItemType.Necklace, Image = 249 }.FriendlyName == "祈祷项链" &&
            new ItemInfo { Name = "圣灵手镯", Type = ItemType.Bracelet, Image = 213 }.FriendlyName == "祈祷手镯" &&
            new ItemInfo { Name = "圣灵戒指", Type = ItemType.Ring, Image = 179 }.FriendlyName == "祈祷戒指", "祈祷系列仍用直译名称");
        check(new ItemInfo { Name = "钢战甲（男）", Type = ItemType.Armour, Shape = 6, Image = 590 }.FriendlyName == "天魔神甲" &&
            new ItemInfo { Name = "泰坦战甲（女）", Type = ItemType.Armour, Shape = 8, Image = 602 }.FriendlyName == "天师长袍", "经典新衣名称遗漏");
        var levels = new List<ItemInfo> { new() { Name = "成长战甲", Type = ItemType.Armour, LevelBased = true, RequiredAmount = 20 },
            new() { Name = "成长战甲1", Type = ItemType.Armour, LevelBased = true, RequiredAmount = 30 }, new() { Name = "成长战甲2", Type = ItemType.Armour, LevelBased = true, RequiredAmount = 40 } };
        check(levels.Select(item => item.FriendlyName).SequenceEqual(["成长战甲·20级", "成长战甲·30级", "成长战甲·40级"]) &&
            Functions.GetRealItem(levels[0], 35, MirClass.Warrior, levels) == levels[1], "成长装备等级显示或原匹配错误");
        check(new ItemInfo { Name = "远古班加[绿]" }.FriendlyName == "远古班加（绿）" &&
            new ItemInfo { Name = "远古班加[紫]" }.FriendlyName == "远古班加（紫）" &&
            new ItemInfo { Name = "元宝令牌1" }.FriendlyName != new ItemInfo { Name = "元宝令牌2" }.FriendlyName,
            "非成长道具的颜色/规格仍被吞掉");
        check(new ItemInfo { Name = "毁灭酒3", Type = ItemType.Potion, Shape = 3, Durability = 180 }.FriendlyName == "毁灭酒（3小时）" &&
            new ItemInfo { Name = "勇气符印2", Type = ItemType.Awakening, Grade = ItemGrade.Legendary }.FriendlyName == "勇气符印（3阶）",
            "限时药品/觉醒材料没有按真实持续时间或原品阶区分");
        var preferences = new ClientPreferences { AutoSell = true, PickupWhitelist = true, PickupNames = ["炼狱"],
            ItemRules = new() { ["炼狱"] = ItemActions.Display | ItemActions.Pickup | ItemActions.Recycle, ["圣灵刀"] = ItemActions.Recycle } };
        ItemCatalogEntry[] catalog = [new(1, power.FriendlyName, power.Type, false, power.Name), new(2, great.FriendlyName, great.Type, false, great.Name)];
        preferences.SetItemCatalog(catalog);
        check(preferences.ForItem(power).HasFlag(ItemActions.Recycle) && !preferences.ForItem(great).HasFlag(ItemActions.Recycle) &&
            preferences.ForItem("修罗").HasFlag(ItemActions.Pickup) && !preferences.ForItem("炼狱").HasFlag(ItemActions.Pickup),
            "名称交换后旧拣取/回收规则串到另一件装备");
        preferences.ItemRules[ItemNames.RuleKey(family[4].Name)] = ItemActions.Display;
        check(!preferences.ForItem(family[4]).HasFlag(ItemActions.Recycle) && preferences.ForItem(family[1]).HasFlag(ItemActions.Recycle),
            "职业变体新规则互相覆盖或旧同名组规则丢失");
        var restored = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(preferences))!;
        restored.SetItemCatalog(catalog);
        check(restored.ForItem(power) == preferences.ForItem(power) && restored.ForItem(family[4]) == preferences.ForItem(family[4]),
            "保存重启后物品规则丢失");
    }
}
