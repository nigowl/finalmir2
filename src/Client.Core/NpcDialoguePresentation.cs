using System.Text.RegularExpressions;

namespace Crystal.Native;

public static class NpcDialoguePresentation
{
    public const string Accent = "e9c76f";
    public static readonly Regex Links = new(@"<+([^<>]+)/@([^<>]+)>+", RegexOptions.Compiled);
    private static readonly Regex Colours = new(@"\{([^{}]+)/([A-Za-z]+)\}", RegexOptions.Compiled);
    private static readonly Regex Divider = new(@"^[\s\-—─━_=＝*＊·.。~～|｜]{3,}$", RegexOptions.Compiled);
    private const string Quantities = @"\d[\d,]*(?:\.\d+)?(?:\s*(?:至|到|~|～|–|-)\s*\d[\d,]*(?:\.\d+)?)?\s*(?:金币|级|点|张|个|枚|小时|分钟|秒|%|％)";

    public static List<string> Normalize(IEnumerable<string> page)
    {
        var result = new List<string>();
        foreach (var original in page.SelectMany(raw => raw.Replace("\r", "").Split('\n')))
        {
            var removed = false;
            var line = Links.Replace(ChineseText.Name(original), match =>
            {
                var caption = PlainText(match.Groups[1].Value).Trim();
                var key = match.Groups[2].Value.Split('/')[0];
                if (key.Equals("exit", StringComparison.OrdinalIgnoreCase) &&
                    (caption is "关闭" or "离开" or "退出" || caption.Equals("close", StringComparison.OrdinalIgnoreCase) ||
                     caption.Equals("exit", StringComparison.OrdinalIgnoreCase) || caption.Equals("leave", StringComparison.OrdinalIgnoreCase)))
                { removed = true; return ""; }
                // 有些旧脚本把交付动作标成“关闭”，保留原动作而不用右上角关闭代替。
                return caption == "关闭" ? $"<继续/@{match.Groups[2].Value}>" : match.Value;
            });
            if (removed)
            {
                line = Regex.Replace(line, @"(?<=>)\s*[-|·｜—]+\s*$|^\s*[-|·｜—]+\s*(?=<)", "");
                if (string.IsNullOrWhiteSpace(line) || Regex.IsMatch(PlainText(line), @"^[\s\-—─━_=＝*＊·.。~～|｜]+$")) continue;
            }
            line = Regex.Replace(line, @"^(<+前往\s*商铺/@[^<>]+>+)\s*可传送到附近店铺[。．.!！]?$", "$1");
            if (Divider.IsMatch(PlainText(line).Trim())) continue;
            if (string.IsNullOrWhiteSpace(line))
            {
                if (result.Count > 0 && result[^1].Length != 0) result.Add("");
                continue;
            }
            var links = Links.Matches(line);
            if (links.Count > 0 && line.TrimStart().StartsWith(links[0].Value, StringComparison.Ordinal) &&
                result.Count > 0 && result[^1].Length != 0 && !Links.IsMatch(result[^1])) result.Add("");
            result.Add(line);
        }
        while (result.Count > 0 && result[^1].Length == 0) result.RemoveAt(result.Count - 1);
        return result;
    }

    public static string PlainText(string text) => Colours.Replace(text, "$1");

    public static (string Action, string Detail) SplitLink(string caption)
    {
        caption = caption.Trim();
        var colour = Colours.Match(caption);
        if (colour.Success && colour.Index == 0 && colour.Length == caption.Length)
        {
            // 整段链接色只表示可点击，旁边说明仍按实际关键信息着色。
            return SplitLink(colour.Groups[1].Value);
        }
        var action = Regex.Match(caption, @"^(特殊修理|修理|卖出|出售|查看|买入|购买|兑换|领取|了解|询问|前往|进入|学习|制作|锻造|寄存|取回|打开|申请|取消|返回)\s*(.+)$");
        if (action.Success) return (action.Groups[1].Value, action.Groups[2].Value.Trim());
        var requirement = Regex.Match(caption, @"^(.+?)(?:\s+(\d[\d,]*(?:级|金币|小时|分钟|秒))|·(\d{1,3}(?:,\d{3})+))$");
        if (requirement.Success) return (PlainText(requirement.Groups[1].Value), requirement.Groups[2].Success ? requirement.Groups[2].Value : $"{{{requirement.Groups[3].Value}/Yellow}}");
        return (PlainText(caption), "");
    }

    public static string[] Keywords(IEnumerable<string> page) => page.SelectMany(line => Links.Matches(line).Cast<Match>())
        .Select(link => Regex.Match(PlainText(link.Groups[1].Value), @"^(?:了解|询问|前往|查看|购买|兑换|进入)\s*(.+)$").Groups[1].Value.Trim())
        .Where(value => value.Length is >= 2 and <= 32 && value is not ("商店" or "任务" or "装备" or "物品" or "武器" or "首饰" or "药品" or "材料" or "市场" or "帮助" or "说明" or "主菜单" or "任务列表" or "技能列表"))
        .Distinct(StringComparer.Ordinal).OrderByDescending(value => value.Length).Take(64).ToArray();

    public static string RichText(string text, string[] keywords)
    {
        var highlights = string.Join('|', keywords.Select(Regex.Escape).Append(Quantities));
        // 原脚本的方括号只作为文字，不能注入富文本或额外的可点击动作。
        string Segment(string value)
        {
            var result = new System.Text.StringBuilder(); var offset = 0;
            foreach (Match match in Regex.Matches(value, highlights))
            { result.Append(Escape(value[offset..match.Index])); result.Append($"[color=#{Accent}]{Escape(match.Value)}[/color]"); offset = match.Index + match.Length; }
            return result.Append(Escape(value[offset..])).ToString();
        }
        var parts = new System.Text.StringBuilder(); var start = 0;
        foreach (Match match in Colours.Matches(text))
        {
            parts.Append(Segment(text[start..match.Index]));
            parts.Append($"[color=#{Colour(match.Groups[2].Value)}]{Escape(match.Groups[1].Value)}[/color]");
            start = match.Index + match.Length;
        }
        return parts.Append(Segment(text[start..])).ToString();
    }

    private static string Escape(string text) => text.Replace("[", "[lb]");
    private static string Colour(string name) => name.ToUpperInvariant() switch
    {
        "RED" or "CRIMSON" or "CORAL" => "eb9287",
        "LIGHTGREEN" or "LIMEGREEN" or "GREENYELLOW" or "SEAGREEN" or "GREEN" => "9cd89b",
        "LIGHTSTEELBLUE" or "LIGHTBLUE" or "ROYALBLUE" or "BLUE" => "a9cce8",
        "GRAY" or "GREY" or "SILVER" => "b8b8b8",
        "WHITE" => "ffffff",
        _ => Accent
    };
}
