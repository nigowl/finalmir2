public static partial class ItemDescriptions
{
    private static readonly Dictionary<string, string> Specific = ChineseText.Read("ItemDescriptions");

    public static bool NeedsUpdate(ItemInfo item) => string.IsNullOrWhiteSpace(item.ToolTip) ||
        item.ToolTip != Default(item) && (item.ToolTip == LegacyDefault(item) || item.ToolTip == PreviousDefault(item) ||
            item.ToolTip == "不会" && (item.FriendlyName is "祝福油" or "探测项链"));
    public static string Text(ItemInfo item) => NeedsUpdate(item) ? Default(item) : item.ToolTip;
    public static string Brief(ItemInfo item) => Text(item).Trim().Split('\n', 2)[0].Trim();

    public static string Default(ItemInfo item)
    {
        if (Specific.TryGetValue(item.Type + "|" + item.FriendlyName, out var description)) return description;
        if (item.IsFishingRod) return "削竹作竿，静候水面一线鱼讯。";
        return item.Type switch
        {
            ItemType.Weapon => "千锤百炼的兵刃，锋口留着砥石的细痕。",
            ItemType.Armour => "针脚与磨痕，记着主人走过的长路。",
            ItemType.Helmet => "老匠锤打成形的头盔，盔沿略有风霜。",
            ItemType.Necklace => "细链托起小巧坠饰，贴身藏着一段旧事。",
            ItemType.Bracelet => "反复打磨的腕饰，内侧还留着匠人的刻痕。",
            ItemType.Ring => "匠人细细琢成的指环，藏着几分旧日心意。",
            ItemType.Belt => "缝线紧密的束带，系住远行人的行装。",
            ItemType.Boots => "鞋底沾着细沙，曾陪主人踏过漫长旅途。",
            ItemType.Stone => "山岩深处凝成的奇石，石心隐有微光。",
            ItemType.Meat => $"采集所得的{item.FriendlyName}，品质以当前肉质为准。",
            ItemType.Food => "坐骑食用的肉料，可留作远行补给。",
            ItemType.Mount => $"可供骑乘的{item.FriendlyName}，装备后按条件骑乘。",
            ItemType.Transform => "随身携带的装扮，使用后暂时改变人物外观。",
            _ => WithoutRepeatedName(PreviousDefault(item), item.FriendlyName)
        };
    }

    private static string WithoutRepeatedName(string text, string name) =>
        text.StartsWith(name + "，", StringComparison.Ordinal) ? text[(name.Length + 1)..] : text;
}
