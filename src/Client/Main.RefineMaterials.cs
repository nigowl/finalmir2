using Crystal.Native;
using Godot;

public partial class Main
{
    private Control refineMaterialsPanel = null!;
    private readonly List<Button> refineMaterialCells = [];
    private readonly ulong[] refineMaterials = new ulong[16];
    private ulong[] itemConfirmMaterials = [];

    private void BuildRefineMaterials()
    {
        refineMaterialsPanel = new Control { Position = new Vector2(12, 200), Size = new Vector2(292, 110), MouseFilter = MouseFilterEnum.Ignore };
        repairPanel.AddChild(refineMaterialsPanel);
        Text(refineMaterialsPanel, "升级材料（每格消耗1件）", 0, 0, 190).AddThemeFontSizeOverride("font_size", 10);
        Button(refineMaterialsPanel, "材料物品", 200, -3, 92, () =>
        {
            questBag.Position = WindowPosition(questBag, repairPanel.Position - new Vector2(questBag.Size.X + 8, 0));
            questBag.Show(); questBag.MoveToFront(); RenderQuestBag();
        });
        for (var i = 0; i < refineMaterials.Length; i++)
        {
            var slot = i;
            var cell = new ItemTipButton { Name = $"RefineMaterial{slot}", Position = new Vector2(i % 8 * 36, 28 + i / 8 * 36),
                Size = new Vector2(32, 32), FocusMode = FocusModeEnum.None, ExpandIcon = true };
            ItemServiceCellBorder(cell, 3); refineMaterialsPanel.AddChild(cell); refineMaterialCells.Add(cell);
            cell.Pressed += () => { if (!ItemServiceBusy()) { refineMaterials[slot] = 0; RefreshRefineMaterials(); } };
        }
    }

    private static void ItemServiceCellBorder(Button cell, int padding)
    {
        var border = new StyleBoxFlat { BgColor = new Color("100d08f5"), BorderColor = new Color("c8a561"),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            ContentMarginLeft = padding, ContentMarginRight = padding, ContentMarginTop = padding, ContentMarginBottom = padding };
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" }) cell.AddThemeStyleboxOverride(state, border);
    }

    private bool SelectRefineMaterialAt(Vector2 position)
    {
        if (!refineMaterialsPanel.IsVisibleInTree()) return false;
        var cell = refineMaterialCells.FindIndex(button => button.GetGlobalRect().HasPoint(position));
        if (cell < 0) return false;
        if (ItemServiceBusy() || draggedItem == repairItem || refineMaterials.Contains(draggedItem)) return true;
        var item = State.User?.Inventory.Concat(State.User.QuestInventory).FirstOrDefault(item => item?.UniqueID == draggedItem);
        if (item == null) return true;
        if (item.Info.Type == ItemType.Weapon) { Log("武器请拖入上方目标格，升级材料使用矿石和首饰等物品。"); return true; }
        refineMaterials[cell] = item.UniqueID; RefreshRefineMaterials(); return true;
    }

    private void RefreshRefineMaterials()
    {
        for (var i = 0; i < refineMaterials.Length; i++)
        {
            var cell = refineMaterialCells[i]; icons.RemoveAll(pair => pair.button == cell); cell.Icon = null;
            var item = State.User?.Inventory.Concat(State.User.QuestInventory).FirstOrDefault(item => item?.UniqueID == refineMaterials[i]);
            if (item == null) refineMaterials[i] = 0;
            else { var sample = item.Clone(); sample.Count = 1; icons.Add((cell, sample)); }
            ItemTooltip(cell, item, "将矿石或首饰拖入；点击移除，每格消耗1件。");
        }
    }
}
