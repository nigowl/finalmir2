using Crystal.Native;
using Godot;
using System.Text.Json;

public partial class Main
{
    private PopupMenu itemContext = null!;
    private ulong contextItem;

    private void BuildItemContext()
    {
        itemContext = new PopupMenu { Name = "ItemContextMenu" }; game.AddChild(itemContext);
        itemContext.IdPressed += action =>
        {
            var item = State.User?.Inventory.Concat(State.User.QuestInventory).FirstOrDefault(item => item?.UniqueID == contextItem);
            if (item?.Info == null) return;
            if (action == 100) { PrepareItemDrop(item.UniqueID); return; }
            if ((ItemActions)action is not (ItemActions.Display or ItemActions.Pickup or ItemActions.Recycle)) return;
            if (!settingsSaveTimer.IsStopped() && !SaveSettings()) return;
            var next = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(preferences))!;
            next.ItemRules[ItemNames.RuleKey(item.Info.Name)] = preferences.ForItem(item.Info) ^ (ItemActions)action;
            if (!PersistSettings(next)) { Log("物品规则保存失败，请稍后重试。", ChatType.Hint); return; }
            itemRuleDraft = new(preferences.ItemRules, StringComparer.OrdinalIgnoreCase); FillItemRuleRows(); recycleRejected.Clear();
        };
    }

    private void ShowItemContext(UserItem item)
    {
        if (scene != "game" || item.Info == null) return;
        contextItem = item.UniqueID; itemContext.Clear();
        itemContext.AddItem(item.Info.FriendlyName, 0); itemContext.SetItemDisabled(0, true);
        itemContext.AddSeparator();
        var actions = preferences.ForItem(item.Info);
        foreach (var (label, flag) in new[] { ("自动回收", ItemActions.Recycle), ("自动拣取", ItemActions.Pickup), ("显示名称", ItemActions.Display) })
        {
            itemContext.AddCheckItem(label, (int)flag);
            itemContext.SetItemChecked(itemContext.ItemCount - 1, actions.HasFlag(flag));
        }
        itemContext.AddSeparator(); itemContext.AddItem("丢弃…", 100);
        itemContext.Position = (Vector2I)GetViewport().GetMousePosition(); itemContext.Popup();
    }
}
