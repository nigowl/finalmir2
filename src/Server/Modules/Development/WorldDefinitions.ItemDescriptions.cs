namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    public int PrepareItemDescriptions()
    {
        var items = World.ItemInfoList.Where(item => string.IsNullOrWhiteSpace(item.ToolTip)).ToArray();
        if (items.Length == 0) return 0;
        var before = items.Select(item => item.ToolTip).ToArray();
        Commit("item-descriptions", () => { foreach (var item in items) item.ToolTip = ItemDescriptions.Default(item); },
            () => { for (var i = 0; i < items.Length; i++) items[i].ToolTip = before[i]; });
        return items.Length;
    }
}
