using Server.ConsoleHost;

internal static class QuestTranslationChecks
{
    public static void Run(Action<bool, string> check)
    {
        var text = ChineseWorldText.Load();
        var original = "[@main]\nYou want to hear the tale again.\nWell if that's what you want.\n<Listen/@next>\n[@next]\n#IF\nCHECKQUEST 143 1\n#ACT\nSET [527] 1\n[Quests]\n143\n-143\n";
        var translated = text.Script(original);
        check(translated.Contains("再说一遍") && translated.Contains("<听故事/@next>"), "隐式NPC对白页未汉化");
        check(translated.Contains("CHECKQUEST 143 1") && translated.Contains("SET [527] 1") && translated.EndsWith("143\n-143\n"), "汉化改写了任务指令或发布编号");
        check(text.Script(translated) == translated, "隐式对白汉化不幂等");
        var quest = "[@Description]\n委托内容\n[@ItemTasks]\nBoarTooth 5\n[@KillTasks]\nWhiteBoar 1\n";
        check(text.Script("[@main]\nSunPotion\n") == "[@main]\nSunPotion\n" && text.Missing.Count == 0, "隐式页的裸物品名污染了旧迁移缺译检测");
        check(text.Script(quest) == quest, "把任务条件或原物品名当作对白翻译");
    }
}
