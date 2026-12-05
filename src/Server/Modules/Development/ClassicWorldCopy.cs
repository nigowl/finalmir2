using System.Text;
using System.Text.RegularExpressions;

namespace Server.ConsoleHost;

public static class ClassicWorldCopy
{
    private static readonly Dictionary<string, string> Lines = new(StringComparer.Ordinal)
    {
        ["欢迎来到传奇2原版引擎测试服，感谢参与测试。"] = "江湖路远，先看看这本行旅手册吧。",
        ["尚未开放。"] = "我这边还没备妥，你先去城里转转吧。",
        ["此功能尚未开放。"] = "这桩事我暂时还办不了，改日再来问问吧。",
        ["高级通行证功能尚未加入。"] = "这张通行证眼下还用不上，先妥善收好吧。",
        ["欢迎 <$USERNAME>，有什么可以帮你？"] = "<$USERNAME>，来啦！今天想办点什么？",
        ["战士技能：请选择想了解的技能。请记住，战士技能主要用于近战。"] = "战士讲究近身出手。想学哪一招，我给你说道说道。",
        ["Who do you wish to summon?"] = "想请哪位同门过来？",
        ["选一位随行伙伴，装备后自动拾物。"] = "带个小家伙上路吧，装备好就会跟着你拾东西。",
        ["宠物最高9级；每级每秒恢复生命、魔力各5点。"] = "它们能养到9级，每升一级，每秒就多恢复5点生命和魔力。",
        ["各式坐骑均已备好鞍具，装备后可用左下骑乘按钮。"] = "鞍具都备好了。挑好坐骑装备上，点左下角的骑乘按钮就能上路。",
        ["最高9阶；进阶保留原编号、忠诚和配件。"] = "最多能养到9阶，进阶后还是原来那匹，忠诚和配件都留着。",
        ["没有回城卷时，成功传送赠送1张。"] = "没带回城卷也别慌，送你到地方时，我会给你备一张。",
        ["附近可能有怪物；背包没有回城卷时赠送1张。"] = "那边可不太平，先备好药。没带回城卷的话，到了地方我送你一张。",
        ["本地危险区域（金币）"] = "附近险地（需付路费）",
        ["城镇安全区（免费）"] = "各地城镇（不收路费）",
    };
    private static readonly Dictionary<string, string> Captions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MudWall SafeZone"] = "盟重土城", ["BugCave"] = "蜈蚣洞", ["StoneTemple"] = "石墓", ["ZumaTemple"] = "祖玛寺庙",
        ["FoxCave"] = "狐狸洞", ["Penal"] = "惩戒洞窟", ["SabukWall"] = "沙巴克", ["SecretCave"] = "秘密通道",
        ["Swamp"] = "沼泽", ["ForgottenCity"] = "遗忘之城", ["Who do you wish to summon?"] = "想请哪位同门过来？"
    };
    public static string Names(string text)
    {
        foreach (var name in ClassicWorldMaps.Names.Where(row => row.Before.Contains('层')).GroupBy(row => row.Before)
            .Where(group => group.Select(row => row.After).Distinct().Count() == 1).Select(group => group.First()).OrderByDescending(row => row.Before.Length))
            text = text.Replace(name.Before, name.After, StringComparison.Ordinal);
        return text.Replace("般若石洞穴", "骨魔洞").Replace("般若寺庙", "牛魔寺庙")
            .Replace("般若岛", "苍月岛").Replace("沃玛森林（北）", "白日门").Replace("道馆废矿", "白日门废矿")
            .Replace("道馆", "白日门").Replace("昆虫洞穴", "虫穴").Replace("战术迷宫", "石墓阵").Replace("祖玛迷宫", "祖玛阁");
    }

    public static string Rewrite(string source, ChineseWorldText translations)
    {
        var translated = translations.Script(source); var lines = translated.Replace("\r\n", "\n").Split('\n'); var say = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var text = lines[i].Trim();
            if (text.StartsWith('[')) { say = text.StartsWith("[@", StringComparison.Ordinal); continue; }
            if (text.StartsWith('#')) { say = text.Equals("#SAY", StringComparison.OrdinalIgnoreCase) || text.Equals("#ELSESAY", StringComparison.OrdinalIgnoreCase); continue; }
            if (!say || text.StartsWith(';') || text.StartsWith("//", StringComparison.Ordinal) || text is "{" or "}") continue;
            text = Lines.GetValueOrDefault(text, text);
            text = Regex.Replace(text, @"(<+)([^<>]+)(/@[^<>]+>+)", match =>
                match.Groups[1].Value + Captions.GetValueOrDefault(match.Groups[2].Value, ChineseText.Name(match.Groups[2].Value)) + match.Groups[3].Value);
            // 页面名和变量仍走原脚本，名称只替换可见正文与链接标题。
            var cursor = 0; var result = new StringBuilder();
            foreach (Match marker in Regex.Matches(text, @"/@[^<>]+(?=>)|<\$[^<>]+>"))
            { result.Append(Names(text[cursor..marker.Index])); result.Append(marker.Value); cursor = marker.Index + marker.Length; }
            result.Append(Names(text[cursor..]));
            lines[i] = Regex.Replace(result.ToString(), @"(?<=>)[ \t　]{3,}(?=<)", "  ");
        }
        return string.Join('\n', lines);
    }
    public static string Notice(string source)
    {
        if (!source.Contains("原版社区/", StringComparison.Ordinal) && !source.Contains("同意上方列出的服务条款", StringComparison.Ordinal) && !source.Contains("引擎测试服", StringComparison.Ordinal)) return source;
        return """
            TITLE=江湖告示
            欢迎来到玛法大陆。

            初来乍到，先向村里的榜使和向导问问，接几桩顺手的委托。
            想去远处，可找各地驿使；进洞前记得备好药品和回城卷。
            沃玛、祖玛、赤月各有珍藏，装备齐全才能走得更远。
            宠物能随行拾物，坐骑能助你赶路；闲时也不妨结识几位同伴。

            行走江湖，多一分照应，少一分凶险。祝各位一路平安。
            """ + "\n";
    }

    public static string TravelGuide(string source, EquipmentSetCatalog catalog)
    {
        const string marker = "; FinalMir2 classic travel guide v1";
        if (source.Contains(marker, StringComparison.Ordinal)) source = source[..source.IndexOf(marker, StringComparison.Ordinal)];
        source = source.Replace("<查看 修行去处/@CLASSICROUTES>  <查看 套装线索/@CLASSICSETS>\n", "", StringComparison.Ordinal);
        var next = source.IndexOf("[@", source.IndexOf("[@", StringComparison.Ordinal) + 2, StringComparison.Ordinal);
        if (next < 0) throw new InvalidDataException("驿使主菜单缺失，未添加游历说明。");
        source = source.Insert(next, "<查看 修行去处/@CLASSICROUTES>  <查看 套装线索/@CLASSICSETS>\n");
        var script = new StringBuilder(source.TrimEnd()).AppendLine().AppendLine(marker);
        script.AppendLine("[@CLASSICROUTES]\n#SAY\n不知道去哪练？先挑能稳稳应付的地方。\n1至15级：比奇城外、骷髅洞。\n15至25级：比奇矿区、沃玛森林。\n25至35级：蜈蚣洞、石墓、沃玛寺庙。\n35至45级：祖玛寺庙、骨魔洞、牛魔寺庙。\n45级以后：赤月深处与远古秘境，最好结伴。\n进洞前，药品、回城卷和装备耐久都看看。\n<返回/@MAIN>");
        script.AppendLine("[@CLASSICSETS]\n#SAY\n想凑套好装备？得先认准要找的几样。\n双镯双戒算4件，再配项链、头盔算6件；\n武器、衣服不算件数。各档奖励叠加，破损、过期不算。\n狐系只算双镯双戒。\n特殊装备仍以各自说明为准。");
        var groups = new[] { "沃玛", "祖玛", "赤月", "苍月", "星王", "昆仑", "三龙", "狐系" };
        for (var i = 0; i < groups.Length; i++) script.AppendLine($"<查看 {groups[i]}线索/@CLASSICSET{i}>");
        script.AppendLine("<返回/@MAIN>");
        string[][] names = [["沃玛战装", "沃玛法装", "沃玛道装"], ["祖玛战装", "祖玛法装", "祖玛道装"], ["圣战套装", "法神套装", "天尊套装"],
            ["苍月套装", "赤霄套装", "青冥套装"], ["星王套装", "皓月套装", "玄门套装"], ["昆仑套装", "蓬莱套装", "瀛洲套装"], ["冰龙套装", "金龙套装", "烛龙套装"],
            ["紫狐套装", "赤狐套装", "青狐套装", "紫电套装", "赤电套装", "青电套装"]];
        var sources = new[] { "沃玛教主、白野猪", "祖玛教主、白野猪", "赤月恶魔、牛魔王", "黄泉教主、牛魔王", "赤月恶魔、牛魔王", "远古祖玛教主、远古黄泉教主", "远古祖玛教主、远古黄泉教主", "白野猪、黄泉教主" };
        for (var i = 0; i < groups.Length; i++)
        {
            script.AppendLine($"[@CLASSICSET{i}]\n#SAY\n{groups[i]}这条线，可多留意{sources[i]}。");
            foreach (var set in catalog.Sets.Where(set => names[i].Contains(set.Name)))
            {
                script.AppendLine(set.Name + "：");
                foreach (var bonus in set.Bonuses.OrderBy(bonus => bonus.Pieces)) script.AppendLine($"{bonus.Pieces}件：{EquipmentSets.BonusText(bonus)}。");
            }
            script.AppendLine("掉落要看机缘，别忘了给自己留条退路。\n<返回套装线索/@CLASSICSETS>  <返回驿站/@MAIN>");
        }
        return script.ToString();
    }
}
