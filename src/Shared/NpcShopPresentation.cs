#nullable enable
using System.Text.RegularExpressions;

public static class NpcShopPresentation
{
    private static readonly Regex Links = new(@"<+([^<>]+)/@([^<>]+)>+", RegexOptions.Compiled);
    private static readonly HashSet<string> Buy = new(StringComparer.OrdinalIgnoreCase) { "BUY", "BUYSELL", "BUYNEW", "BUYSELLNEW", "BUYUSED" };
    public static bool Combined(string key) => key.Equals("[@BUYSELL]", StringComparison.OrdinalIgnoreCase) || key.Equals("[@BUYSELLNEW]", StringComparison.OrdinalIgnoreCase);

    public static List<string> Format(IEnumerable<string> speech, IEnumerable<ItemType>? supported)
    {
        var lines = speech.ToArray(); var types = supported?.Distinct().ToArray() ?? [];
        var repair = types.Where(type => new ItemInfo { Type = type }.IsEquipment).ToArray();
        var explicitSell = lines.SelectMany(line => Links.Matches(line).Cast<Match>()).Any(link => Key(link) == "SELL");
        var result = new List<string>();
        foreach (var original in lines)
        {
            var extras = new List<string>(); var line = original;
            foreach (var link in Links.Matches(original).Cast<Match>().Reverse())
            {
                var key = Key(link); string? caption = null;
                if (Buy.Contains(key)) caption = "查看 商店";
                else if (key == "SELL") caption = types.Length == 0 ? "" : "卖出 " + Category(types);
                else if (key is "REPAIR" or "SREPAIR") caption = repair.Length == 0 ? "" : (key == "SREPAIR" ? "特殊修理 " : "修理 ") + Category(repair);
                if (caption == null) continue;
                var tail = line[(link.Index + link.Length)..];
                tail = Regex.Replace(tail, @"^\s*(?:(?:商店|商品|武器|装备|首饰|衣服|盔甲|药品|物品|材料)[。．.!！]?|[。．.!！])", "");
                line = line[..link.Index] + (caption.Length == 0 ? "" : $"<{caption}/@{link.Groups[2].Value}>") + tail;
                if (key is "BUYSELL" or "BUYSELLNEW" && !explicitSell && types.Length > 0)
                    extras.Add($"<卖出 {Category(types)}/@{link.Groups[2].Value}>");
            }
            if (original.Length == 0 || !string.IsNullOrWhiteSpace(line)) result.Add(line);
            result.AddRange(extras.AsEnumerable().Reverse());
        }
        return result;
    }

    private static string Key(Match match) => match.Groups[2].Value.Split('/')[0].ToUpperInvariant();
    private static string Category(ItemType[] types) => types.Length == 1 ? types[0].ToLocalizedString() :
        types.All(type => type is ItemType.Ring or ItemType.Bracelet or ItemType.Necklace) ? "首饰" :
        types.All(type => new ItemInfo { Type = type }.IsEquipment) ? "装备" : "物品";
}
