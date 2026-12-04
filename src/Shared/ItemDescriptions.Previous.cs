public static partial class ItemDescriptions
{
    // 保留上一版生成规则，升级时只替换精确命中的自动说明。
    private static readonly Dictionary<string, string> PreviousSpecific = ChineseText.Read("ItemDescriptions.Previous");

    private static string PreviousDefault(ItemInfo item)
    {
        if (PreviousSpecific.TryGetValue(item.Type + "|" + item.FriendlyName, out var description)) return description;
        if (item.IsFishingRod) return "握持的钓竿，配齐钩线鱼饵后垂钓。";
        if (item.IsEquipment && item.Type is not (ItemType.Torch or ItemType.Mount or ItemType.Reins or ItemType.Bells or ItemType.Saddle or ItemType.Ribbon or ItemType.Mask)) return PreviousEquipment(item);
        var name = item.FriendlyName;
        return item.Type switch
        {
            ItemType.Amulet => item.Shape switch { 1 => "施毒用绿毒粉，使目标持续损血。", 2 => "施毒用红毒粉，削弱目标防御。", 3 => "施展复活术所需的护身符。", _ => "火符、召唤等道术消耗的符纸。" },
            ItemType.Torch when MagicBloodStone.IsStone(item) => "储存血魔能量，自动补充生命与魔力。",
            ItemType.Torch => item.Light > 0 ? $"{name}，照亮周围的随身光源。" : $"{name}，提供{Trait(item).TrimEnd('的')}增益。",
            ItemType.Potion => Potion(item),
            ItemType.Scroll => EquipmentAppraisal.IsScroll(item) ? "鉴定一件装备，揭示其隐藏品质。" : item.Shape switch
            {
                0 => "脱离当前地牢，返回附近出口。", 1 => "返回本人绑定的城镇安全区。", 2 => "在允许的地图内随机改变位置。",
                3 => "尝试提升武器幸运，也可能失败。", 4 => "修复武器，可能损失最大耐久。", 5 => "完整修复武器，不损失最大耐久。",
                6 => "用于复活，使用受原地图规则限制。", 8 => "向当前地图发出喊话。", 9 => "向全服发出喊话。", 11 => "返回本人所属行会领地。",
                _ => $"{name}，按对应许可使用。"
            },
            ItemType.Ore => $"{name}原料，纯度体现矿石成色。",
            ItemType.Meat => $"{name}食材，品质以当前肉质为准。",
            ItemType.Fish => $"垂钓所得的{name}，可留作食材。",
            ItemType.Food => $"{name}饲料，用于坐骑补给。",
            ItemType.CraftingMaterial => $"{name}，留作配方或委托所需原料。",
            ItemType.Quest => $"{name}，按已接任务要求收集交付。",
            ItemType.Book => (Spell)item.Shape == Spell.FastMove ? "瞬步修习书，原引擎尚未实现施放。" : $"记载{name}的修习方法。",
            ItemType.Gem => item.Shape switch
            {
                1 or 5 => "用于修复武器、项链或手部饰品。", 2 or 6 => "用于修复衣服、头盔、腰带或鞋。", 7 => "用于装备开孔，须符合开孔条件。",
                _ => $"{name}，用于对应装备强化。"
            },
            ItemType.Mount => $"{name}坐骑，装备后按条件骑乘。",
            ItemType.Reins => $"{name}，安装在坐骑缰绳栏。", ItemType.Bells => $"{name}，安装在坐骑铃铛栏。",
            ItemType.Saddle => $"{name}，安装在坐骑马鞍栏。", ItemType.Ribbon => $"{name}，安装在坐骑饰带栏。", ItemType.Mask => $"{name}，安装在坐骑面具栏。",
            ItemType.Hook => "钓竿用鱼钩，参与垂钓判定。", ItemType.Float => "钓竿用浮漂，辅助观察鱼讯。", ItemType.Bait => "装在钓竿上的鱼饵，垂钓时消耗。",
            ItemType.Finder => "钓竿用探测器，辅助寻找鱼群。", ItemType.Reel => "装在钓竿上的线轮，辅助收线。",
            ItemType.Pets => item.Shape switch
            {
                <= 10 => $"{name}，孵化后获得对应灵宠。", 20 => "为已有灵宠改名的镜子。", 21 => "用于灵宠相关操作的黑色灵石。",
                22 or 23 => $"{name}，为灵宠补充食物。", 24 => "复活灵宠，复活后仍需喂食。", 25 => "开启后随机获得箱中物品。",
                26 => $"{name}，提供对应临时增益。", 28 => "使用后临时增加背包容量。", _ => $"{name}，用于灵宠培养。"
            },
            ItemType.Transform => $"{name}装扮，暂时改变人物外观。",
            ItemType.Awakening => $"{name}，用于对应装备觉醒。", ItemType.Socket => $"{name}，用于装备孔位镶嵌。",
            ItemType.Script => $"{name}，双击触发对应物品效果。", ItemType.Deco => $"{name}，用于布置装饰。",
            ItemType.MonsterSpawn => $"{name}，在允许区域召出怪物。", ItemType.SiegeAmmo => $"{name}，供攻城器械使用。",
            ItemType.SealedHero => "封存英雄身份与成长，双击尝试解封。",
            _ => $"{name}，请按对应任务或服务使用。"
        };
    }

    private static string Potion(ItemInfo item)
    {
        var stats = item.Stats;
        if (item.Shape == 2) return "临时解开诅咒，允许卸下受咒装备。";
        if (item.Shape == 4) return "限时提高打怪经验，时长见物品规格。";
        if (item.Shape == 5) return "限时提高掉落加成，时长见物品规格。";
        if (item.Shape == 3)
        {
            var effects = new[] { (Stat.MaxDC, "攻击"), (Stat.MaxMC, "魔法"), (Stat.MaxSC, "道术"), (Stat.AttackSpeed, "攻速"),
                (Stat.HP, "生命"), (Stat.MP, "魔力"), (Stat.MaxAC, "防御"), (Stat.MaxMAC, "魔御"), (Stat.BagWeight, "负重") }
                .Where(pair => stats[pair.Item1] > 0).Select(pair => pair.Item2);
            var effect = string.Join("、", effects);
            return effect.Length == 0 ? "临时增益药剂，使用前核对属性。" : $"限时增强{effect}，时长见规格。";
        }
        var target = string.Join("、", new[] { (Stat.HP, "生命"), (Stat.MP, "魔力") }.Where(pair => stats[pair.Item1] > 0).Select(pair => $"{stats[pair.Item1]}点{pair.Item2}"));
        return target.Length == 0 ? "药品规格与使用效果见当前属性。" : $"{(item.Shape == 0 ? "逐渐" : "即时")}恢复{target}。";
    }

    private static string PreviousEquipment(ItemInfo item)
    {
        var name = item.FriendlyName;
        var form = item.Type switch { ItemType.Weapon => "兵刃", ItemType.Armour => "衣甲", ItemType.Helmet => "头盔", ItemType.Necklace => "项饰", ItemType.Bracelet => "腕饰", ItemType.Ring => "戒指", ItemType.Belt => "腰带", ItemType.Boots => "鞋靴", _ => "佩石" };
        return $"{name}，{Trait(item)}{form}。";
    }

    private static string Trait(ItemInfo item)
    {
        var stats = item.Stats;
        if (stats[Stat.AttackSpeed] > 0) return "增快攻速的";
        if (stats[Stat.Luck] > 0) return "附有幸运的";
        if (stats[Stat.Accuracy] > 0) return "助长命中的";
        if (stats[Stat.Agility] > 0) return "增添敏捷的";
        if (stats[Stat.MaxSC] > Math.Max(stats[Stat.MaxDC], stats[Stat.MaxMC])) return "助长道术的";
        if (stats[Stat.MaxMC] > stats[Stat.MaxDC]) return "助长魔法的";
        if (stats[Stat.MaxDC] > 0) return "助长攻击的";
        if (stats[Stat.MaxAC] > 0 && stats[Stat.MaxMAC] > 0) return "兼顾物防魔御的";
        if (stats[Stat.MaxAC] > 0) return "抵御物理伤害的";
        if (stats[Stat.MaxMAC] > 0) return "增强魔御的";
        if (stats[Stat.HP] > 0 && stats[Stat.MP] > 0) return "扩充生命魔力的";
        if (stats[Stat.HP] > 0) return "扩充生命的";
        if (stats[Stat.MP] > 0) return "扩充魔力的";
        return "随身佩用的";
    }
}
