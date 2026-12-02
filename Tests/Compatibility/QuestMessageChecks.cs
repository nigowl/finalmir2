using Server.MirDatabase;
using Server.MirEnvir;

internal static class QuestMessageChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var quests = Envir.Main.QuestInfoList;
        var quest = new QuestInfo { Index = 99991, GotoMessage = "Listen to Perry's Story" };
        quest.KillTasks.Add(new QuestKillTask { Monster = new MonsterInfo(), Count = 1, Message = "Kill a RootSpider in TreePath" });
        quest.ItemTasks.Add(new QuestItemTask { Item = new ItemInfo(), Count = 1, Message = "Collect the Boar's Tooth" });
        quest.FlagTasks.Add(new QuestFlagTask { Number = 1, Message = "Speak with the TrainerTaoist" });
        quests.Add(quest);
        try
        {
            var progress = new QuestProgressInfo(quest.Index); progress.UpdateTasks();
            check(progress.TaskList.Count == 3 && progress.TaskList.Any(line => line.Contains("幻影蜘蛛")) &&
                progress.TaskList.Any(line => line.Contains("野猪牙")) && progress.TaskList.Any(line => line.Contains("传功道长")), "任务子项未使用统一中文显示");
            quest.KillMessage = "Find the LostSouls Body"; quest.ItemMessage = "Find the Stone in Stone Temple"; quest.FlagMessage = "Listen to Abel's Story";
            progress.EndDateTime = DateTime.UtcNow; progress.UpdateTasks();
            check(progress.TaskList.Any(line => line.Contains("亡魂的遗体")) && progress.TaskList.Any(line => line.Contains("石墓")) &&
                progress.TaskList.Any(line => line.Contains("燕离")) && progress.TaskList.Any(line => line.Contains("裴老先生")), "任务汇总/交付消息仍显示原英文");
            check(ChineseText.Name("custom-unknown") == "custom-unknown", "任务显示翻译改写了未定义的文字");
        }
        finally { quests.Remove(quest); }
    }
}
