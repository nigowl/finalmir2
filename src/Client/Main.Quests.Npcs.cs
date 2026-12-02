using Crystal.Native;
using Godot;

public partial class Main
{
    private void OpenQuestNpcList()
    {
        questNpc = 0; availableNpcPage = true; completedQuestPage = false; selectedQuest = 0;
        availableNpcMap = State.Map?.MapIndex ?? -1;
        questList.Show();
        foreach (var quest in State.QuestDefinitions.Values.Where(State.CanAcceptQuest)) RequestQuestNavigation(quest.Index);
        RenderQuests();
    }

    private void RenderQuestNpcList()
    {
        var available = State.QuestDefinitions.Values.Where(State.CanAcceptQuest).ToArray();
        var entries = available.Select(quest => (Quest: quest, Target: State.QuestNavigation.TryGetValue(quest.Index, out var route) && route.OriginMap == availableNpcMap
            ? route.Targets.FirstOrDefault(target => target.NpcId == quest.NPCIndex && target.MapIndex == availableNpcMap) : null))
            .Where(entry => entry.Target != null).GroupBy(entry => entry.Target!.NpcId)
            .OrderBy(group => NpcLabels.Read(group.First().Target!.Name).Name, StringComparer.Ordinal);
        foreach (var group in entries)
        {
            var entry = group.First(); var target = entry.Target!;
            var name = NpcLabels.Read(target.Name).Name;
            var row = QuestTextStyle(new Button { Name = "AvailableQuestNpc", Text = $"{name}（{target.Location.X},{target.Location.Y}） · {group.Count()}项",
                TooltipText = string.Join('\n', group.Select(item => item.Quest.Name)), Alignment = HorizontalAlignment.Left,
                FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 26), SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis });
            row.Pressed += () => NavigateQuest(entry.Quest.Index, target.Id); questRows.AddChild(row);
        }
        if (questRows.GetChildCount() == 0) questRows.AddChild(new Label {
            Text = available.Any(quest => !State.QuestNavigation.TryGetValue(quest.Index, out var route) || route.OriginMap != availableNpcMap)
                ? "正在查询当前地图可接任务NPC…" : "当前地图没有可接任务的NPC。", AutowrapMode = TextServer.AutowrapMode.WordSmart });
    }
}
