using System.Text.RegularExpressions;

public static class ItemNames
{
    private static readonly Dictionary<string, string> Names = ChineseText.Read("ItemNames");

    public static string RuleKey(string name) => "item:" + name;
    public static string LegacyName(string name) => Regex.Replace(Regex.Replace(name, @"\d+$", ""), @"\[[^\]]*\]", "");

    public static string Display(ItemInfo item)
    {
        // 精确校对的专名已含器型、男女配对和阶梯字，不再叠加通用变体前后缀。
        if (Names.TryGetValue($"{item.Name}|{item.Type}|{item.Shape}|{item.Image}|{item.RequiredClass}|{item.RequiredGender}|{item.Grade}|display", out var exact)) return exact;
        var name = item.Name;
        var suffix = Regex.Match(name, @"\d+$").Value;
        var timed = item.Type == ItemType.Potion && item.Shape is >= 3 and <= 5 && item.Durability > 0 && suffix.Length > 0;
        if (item.ClassBased || item.LevelBased || timed || item.Type == ItemType.Awakening) name = name[..^suffix.Length];
        // 已汉化名称可能与另一件经典装备同名，核对原外观后再校正，不能仅按中文词替换。
        name = Names.GetValueOrDefault($"{name}|{item.Type}|{item.Shape}|{item.Image}",
            Names.GetValueOrDefault(name, ChineseText.ItemName(name))).Replace('[', '（').Replace(']', '）');
        if (item.IsEquipment) return EquipmentName(item, name, suffix);
        var details = new List<string>();
        if (item.LevelBased && item.RequiredType == RequiredType.Level) details.Add(item.RequiredAmount + "级");
        if (timed) details.Add(item.Durability % 60 == 0 ? item.Durability / 60 + "小时" : item.Durability + "分钟");
        if (item.Type == ItemType.Awakening) details.Add((int)item.Grade + "阶");
        if (item.Type == ItemType.Transform && ChineseText.ItemName(item.Name) == "礼服2（男）") details.Add("款式" + item.Shape);
        return details.Count == 0 ? name : name + "（" + string.Join("·", details) + "）";
    }
    private static string EquipmentName(ItemInfo item, string name, string suffix)
    {
        var female = name.Contains("（女）") || name.Contains("(F)") || item.RequiredGender == RequiredGender.Female;
        var gendered = female || name.Contains("（男）") || name.Contains("(M)") || item.RequiredGender == RequiredGender.Male;
        name = Regex.Replace(name, @"[（(](男|女|M|F)[）)]", "");
        // 经典专名已有男女区别；其余衣服使用器物字尾配对，限制仍由原定义决定。
        if (item.Type == ItemType.Armour && name == "布衣" && !female) name = "布甲";
        if (item.Type == ItemType.Armour && gendered && female &&
            name is not ("圣战宝甲" or "霓裳羽衣" or "天师长袍" or "布衣"))
            name = name.EndsWith("长袍") ? name[..^2] + "长裳" : name.EndsWith("法袍") ? name[..^2] + "法裳" :
                name.EndsWith("盔甲") ? name[..^2] + "战衣" : name.EndsWith("战甲") ? name[..^2] + "战衣" :
                name.EndsWith("甲") ? name[..^1] + "衣" : name.EndsWith("衣") ? name[..^1] + "裳" : name + "裳";
        foreach (var (role, title) in new[] { ("战士", "烈锋"), ("法师", "玄灵"), ("道士", "清虚"), ("刺客", "暗影"), ("弓箭手", "逐日") })
        {
            if (name.Contains("（" + role + "）")) name = title + name.Replace("（" + role + "）", "");
        }
        var tier = "";
        name = Regex.Replace(name, @"[（(](寶物?|聖物?|神物?)[）)]", match => {
            tier = match.Groups[1].Value[0] switch { '寶' => "·宝阶", '聖' => "·圣阶", _ => "·神阶" };
            return "";
        });
        if (item.ClassBased && item.RequiredClass != RequiredClass.None)
        {
            if (item.Type == ItemType.Weapon)
            {
                var stem = Regex.Replace(name, @"(之刃|双刃|轻剑|法杖|长弓|战刃|刀|剑|弓)$", "");
                name = stem + (item.RequiredClass switch {
                    RequiredClass.Warrior => "战刃", RequiredClass.Wizard => "灵刃", RequiredClass.Taoist => "道剑",
                    RequiredClass.Assassin => "双刃", RequiredClass.Archer => "长弓", _ => "灵兵" });
            }
            else name = (item.RequiredClass switch {
                RequiredClass.Warrior => "烈锋", RequiredClass.Wizard => "玄灵", RequiredClass.Taoist => "清虚",
                RequiredClass.Assassin => "暗影", RequiredClass.Archer => "逐日", _ => "灵御" }) + name;
        }
        else if (item.ClassBased && suffix.Length > 0)
            name = (suffix == "4" ? "暗影" : suffix == "5" ? "逐日" : "原初") + name;
        name = Regex.Replace(name, @"[（(\[]([^）)\]]*)[）)\]]", match => match.Groups[1].Value switch {
            "寶" or "寶物" => "宝阶", "聖" or "聖物" => "圣阶", "神" or "神物" => "神阶",
            "高级" => "精制", "精制" => "精制", "小" => "小型", "中" => "中型", "大" => "大型", "特大" => "特大型",
            "金龍" => "金龙", "新" => "新生", "慶" => "庆典", "幻影當籤" => "幻影", var value => value });
        // 原译名中直接夹带职业字样的少数装备也用器物称呼，技能书等非装备不受影响。
        name = name.Replace("法师", "玄灵").Replace("道士", "清虚").Replace("战士", "烈锋").Replace("刺客", "暗影").Replace("弓箭手", "逐日");
        if (item.LevelBased && item.RequiredType == RequiredType.Level) name += "·" + item.RequiredAmount + "级";
        if (name == "坚韧华剑" && item.Type == ItemType.Weapon && item.Shape == 100 && item.Image == 2259 && item.Grade == ItemGrade.None)
            name = "素铁华剑";
        return name + tier;
    }

}
