using System.Text.RegularExpressions;
using Crystal.Native;

internal static class NpcDialoguePresentationChecks
{
    public static void Run(Action<bool, string> check)
    {
        var input = new[] { "", "我是陶考官，入场须持比奇令牌。", "<查看 商店/@BUYSELL>", "<了解 比奇令牌/@HELP>", "<关闭/@exit>", "" };
        check(NpcDialoguePresentation.Normalize(["<Use./@main-1> teleport to village stores"]).Single() == "<前往商铺/@main-1>", "路标对白残留英文或改变原跳转");
        check(NpcDialoguePresentation.SplitLink("买入 头盔") == ("买入", "头盔"), "买入入口未按操作和品类分列");
        var normalized = NpcDialoguePresentation.Normalize(input);
        check(normalized.SequenceEqual(new[] { input[1], "", input[2], input[3] }), "正文与功能未分组或关闭链接仍可见");
        check(input[4] == "<关闭/@exit>", "规范化改写了原脚本");
        check(NpcDialoguePresentation.Normalize([" ", "---", "====", "　", "说明", "", "", "<操作/@DO>", "----"]).SequenceEqual(new[] { "说明", "", "<操作/@DO>" }),
            "装饰线、首尾空行或连续空行没有清理");
        check(NpcDialoguePresentation.Normalize(["<返回/@Main> - <<关闭/@EXIT/Yellow>>"]).Single() == "<返回/@Main>", "移除关闭后遗留多余分隔符或破坏返回链接");
        check(NpcDialoguePresentation.Normalize(["<<{关闭/Red}/@Exit/Yellow>>"]).Count == 0, "双尖括号/颜色关闭未移除");
        check(NpcDialoguePresentation.Normalize(["<关闭/@Quest8>"]).Single() == "<继续/@Quest8>", "名为关闭的真实任务动作丢失");
        check(NpcDialoguePresentation.Normalize(["<取消/@exit> <否/@exit> <离开/@realAction>"]).Single() == "<取消/@exit> <否/@exit> <离开/@realAction>",
            "移除纯退出时误删取消/否/实际离开动作");
        check(NpcDialoguePresentation.Normalize(["-1金币与50%规则不变。", "对白中的---有意义。"]).Count == 2, "正文中的数值或横线被误删");
        check(NpcDialoguePresentation.Normalize(normalized).SequenceEqual(normalized), "规范化不幂等，重复显示累计空白");
        var keywords = NpcDialoguePresentation.Keywords(normalized);
        check(keywords.SequenceEqual(new[] { "比奇令牌" }), "未提取当前菜单关键词，或把商店/任务泛称标为重点");
        check(NpcDialoguePresentation.RichText(input[1], keywords).Contains("[color=#e9c76f]比奇令牌[/color]"), "菜单涉及物品没有在正文高亮");
        var rich = NpcDialoguePresentation.RichText("需要35至45级，消耗2,000金币和1张卷轴。", []);
        check(rich.Contains("[color=#e9c76f]35至45级[/color]") && rich.Contains("[color=#e9c76f]2,000金币[/color]") && rich.Contains("[color=#e9c76f]1张[/color]"),
            "等级/费用/数量没有高亮");
        foreach (var colour in new[] { "Red", "CORAL", "Crimson", "GOLD", "KHAKI", "KHAI", "LightSteelBlue", "lightgreen", "LightBlue", "Gray", "ORANGE", "LIMEGREEN", "GREENYELLOW", "SEAGREEN", "ROYALBLUE" })
        {
            var value = NpcDialoguePresentation.RichText($"普通{{重点/{colour}}}普通", []);
            check(value.StartsWith("普通[color=#") && value.EndsWith("]重点[/color]普通") && !value.Contains('{'), $"现有脚本强调色未显示：{colour}");
        }
        var escaped = NpcDialoguePresentation.RichText("[url=bad]动作[/url]{[color=bad]词/Red}", []);
        check(escaped.StartsWith("[lb]url=bad]动作[lb]/url]") && escaped.Contains("[lb]color=bad]词"), "NPC文本可注入额外富文本/动作");
        check(NpcDialoguePresentation.PlainText("{比奇/Yellow}  <$OUTPUT(10)>  [普通]") == "比奇  <$OUTPUT(10)>  [普通]", "颜色剥离误吞模板、空格或字面方括号");
        check(NpcDialoguePresentation.SplitLink("查看 商店") == ("查看", "商店") &&
            NpcDialoguePresentation.SplitLink("卖出 物品") == ("卖出", "物品") &&
            NpcDialoguePresentation.SplitLink("特殊修理 武器") == ("特殊修理", "武器"), "商店操作和普通对象未分列");
        check(NpcDialoguePresentation.SplitLink("查看市场") == ("查看", "市场") &&
            NpcDialoguePresentation.SplitLink("学习 基本剑术") == ("学习", "基本剑术"), "无空格或其他NPC动作未统一分列");
        check(NpcDialoguePresentation.SplitLink("了解 {比奇令牌/Yellow}") == ("了解", "{比奇令牌/Yellow}"), "关键信息的原脚本颜色丢失");
        check(NpcDialoguePresentation.SplitLink("{查看 商店/Yellow}") == ("查看", "商店"), "整段链接色使普通说明也被高亮");
        check(NpcDialoguePresentation.SplitLink("基本剑术 7级") == ("基本剑术", "7级") &&
            NpcDialoguePresentation.SplitLink("天然洞穴·2,000") == ("天然洞穴", "{2,000/Yellow}"), "等级/费用未分列或费用丢失");
        check(NpcDialoguePresentation.SplitLink("天然洞穴·第1层") == ("天然洞穴·第1层", "") &&
            NpcDialoguePresentation.SplitLink("Who do you wish to summon?") == ("Who do you wish to summon?", "") &&
            NpcDialoguePresentation.SplitLink("确认前往") == ("确认前往", ""), "未知文字或完整确认动作被猜测改写");
        check(NpcDialoguePresentation.RichText("商店、物品、市场、帮助、说明、任务列表", NpcDialoguePresentation.Keywords([
            "<查看 商店/@SHOP> <查看市场/@MARKET> <了解 帮助/@HELP> <了解 说明/@INFO> <查看 任务列表/@QUEST>"])) == "商店、物品、市场、帮助、说明、任务列表",
            "非关键信息仍被自动高亮");
    }

    public static void Audit(string directory)
    {
        var files = Directory.GetFiles(directory, "*.txt", SearchOption.AllDirectories); var links = 0; var removed = 0; var continued = 0;
        foreach (var file in files)
        {
            var source = File.ReadAllLines(file); var result = NpcDialoguePresentation.Normalize(source);
            var before = source.SelectMany(line => NpcDialoguePresentation.Links.Matches(line).Cast<Match>()).ToArray();
            var after = result.SelectMany(line => NpcDialoguePresentation.Links.Matches(line).Cast<Match>()).ToArray();
            var realBefore = before.Where(match => !match.Groups[2].Value.Split('/')[0].Equals("exit", StringComparison.OrdinalIgnoreCase));
            var realAfter = after.Where(match => !match.Groups[2].Value.Split('/')[0].Equals("exit", StringComparison.OrdinalIgnoreCase));
            if (!realBefore.Select(match => match.Groups[2].Value).SequenceEqual(realAfter.Select(match => match.Groups[2].Value)))
                throw new Exception("NPC实际动作键、顺序或颜色后缀改变：" + file);
            if (after.Any(match => NpcDialoguePresentation.PlainText(match.Groups[1].Value).Trim() == "关闭"))
                throw new Exception("规范化后遗留关闭：" + file);
            if (!NpcDialoguePresentation.Normalize(result).SequenceEqual(result)) throw new Exception("重复规范化不稳定：" + file);
            links += before.Length; removed += before.Length - after.Length;
            continued += realBefore.Count(match => NpcDialoguePresentation.PlainText(match.Groups[1].Value).Trim() == "关闭");
        }
        if (files.Length == 0) throw new Exception("NPC检查目录为空。");
        Console.WriteLine($"PASS NPC dialogue audit: {files.Length} scripts, {links} links, {removed} redundant exits hidden, {continued} task actions retained as 继续; other action keys/order unchanged.");
    }
}
