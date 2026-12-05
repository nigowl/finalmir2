using Crystal.Native;
using Godot;

public partial class Main
{
    private Tree itemRuleTable = null!;
    private CheckBox autoEquip = null!;
    private CheckBox recycleWeakerEquipment = null!, recycleOtherClassEquipment = null!, recycleEquipmentQualityProtection = null!;
    private OptionButton recycleEquipmentQuality = null!;
    private LineEdit itemRuleSearch = null!;
    private CheckBox itemRuleOwnedOnly = null!;
    private Dictionary<string, ItemActions> itemRuleDraft = new(StringComparer.OrdinalIgnoreCase);

    private void BuildItemSettings(Control page)
    {
        autoSell = SettingToggle(page, "自动回收（手动、挂机均生效）", 2); autoSell.Name = "AutoRecycle"; autoSell.Size = new Vector2(190, 28);
        autoSell.TooltipText = "开启后按物品规则和下方装备条件自动回收；手动回收仍可使用。未鉴定装备仅明确勾选后按普通属性计价，任务、绑定、强化等保护继续生效。";
        recycleWeakerEquipment = SettingToggle(page, "回收低属性装备", 30); recycleWeakerEquipment.Name = "RecycleWeakerEquipment";
        recycleWeakerEquipment.Size = new Vector2(190, 28);
        recycleWeakerEquipment.TooltipText = "需开启自动回收。按职业综合评分比较，同部位已穿评分均更高时回收；同分、空槽或当前英雄仍可用的保留。损坏装备按修复后属性比较，品质、绑定、强化与套装等保护仍生效。";
        recycleOtherClassEquipment = SettingToggle(page, "回收非本职业装备", 30); recycleOtherClassEquipment.Name = "RecycleOtherClassEquipment";
        recycleOtherClassEquipment.Position = new Vector2(205, 30); recycleOtherClassEquipment.Size = new Vector2(195, 28);
        recycleOtherClassEquipment.TooltipText = "需开启自动回收。与低属性条件为“满足任一即可”；按穿戴职业及明确的武器用途标签筛选，人物或当前英雄适用的仍保留；屠龙、炼狱等虽可跨职业穿戴，按战士用途判断。真正通用、未鉴定、特殊及套装装备仍保护。";
        autoSell.Toggled += _ => RefreshEquipmentRecycleSettings();
        recycleEquipmentQualityProtection = SettingToggle(page, "品质保护", 2); recycleEquipmentQualityProtection.Name = "RecycleEquipmentQualityProtection";
        recycleEquipmentQualityProtection.Position = new Vector2(205, 2);
        recycleEquipmentQualityProtection.Size = new Vector2(88, 28);
        recycleEquipmentQualityProtection.TooltipText = "开启后，指定物品名单、低属性、非本职业及手动回收都先遵守品质保护。仅保留高于所选档位的装备，本档及以下仍可回收；例如选择精品只保护极品。关闭后不按品质筛选。未鉴定、绑定、强化、套装和任务等保护仍生效。";
        recycleEquipmentQualityProtection.Toggled += _ => RefreshEquipmentRecycleSettings();
        Text(page, "高于", 295, 2, 24).Size = new Vector2(24, 28);
        recycleEquipmentQuality = new OptionButton { Name = "RecycleEquipmentProtectAboveQuality", Position = new Vector2(322, 3), Size = new Vector2(1, 26), FitToLongestItem = true,
            TooltipText = "选择品质档位；启用品质保护时，高于此档位的装备不会自动或手动回收。" };
        foreach (var label in new[] { "普通", "良品", "上品", "精品", "极品" }) recycleEquipmentQuality.AddItem(label);
        page.AddChild(recycleEquipmentQuality);
        recycleEquipmentQuality.Size = new Vector2(recycleEquipmentQuality.GetCombinedMinimumSize().X, 26);
        recycleEquipmentQuality.ItemSelected += _ => { recycleRejected.Clear(); SettingsChanged(); };
        autoEquip = SettingToggle(page, "自动穿戴装备", 59); autoEquip.Name = "AutoEquip";
        autoEquip.TooltipText = "发现人物或当前已召唤英雄符合各自职业、性别、等级、属性和负重要求，且各项属性不降低、至少一项更好的装备时，弹窗提示，5秒后自动确认穿戴。提示明确穿戴对象；取消后本次登录不再向该对象提示该件。不会替换已有的特殊效果或套装装备。";
        autoEquip.Toggled += enabled => { if (!loadingSettings && !enabled) CancelAutoEquip(false); };
        itemRuleSearch = new LineEdit { Name = "ItemRuleSearch", Position = new Vector2(10, 89), Size = new Vector2(185, 25), PlaceholderText = "搜索物品名称" };
        page.AddChild(itemRuleSearch); itemRuleSearch.TextChanged += _ => FillItemRuleRows();
        itemRuleOwnedOnly = new CheckBox { Name = "ItemRuleOwnedOnly", Text = "仅显示背包物品", Position = new Vector2(205, 88), Size = new Vector2(195, 28), FocusMode = FocusModeEnum.None };
        StyleCheckBox(itemRuleOwnedOnly); page.AddChild(itemRuleOwnedOnly);
        AddSettingHelp(itemRuleOwnedOnly, "仅显示背包物品", "只筛选本人普通背包和材料物品栏当前持有的物品，可与名称搜索组合。筛选外已有规则保持；表头批量操作只处理当前筛选结果。");
        itemRuleOwnedOnly.Toggled += _ => FillItemRuleRows();
        itemRuleTable = new Tree { Name = "ItemRuleTable", Position = new Vector2(10, 123), Size = new Vector2(390, 116),
            Columns = 4, ColumnTitlesVisible = true, HideRoot = true, HideFolding = true };
        page.AddChild(itemRuleTable);
        string[] titles = ["显示", "拣取", "回收", "物品"];
        for (var i = 0; i < 4; i++)
        {
            itemRuleTable.SetColumnTitle(i, titles[i]); itemRuleTable.SetColumnExpand(i, i == 3);
            itemRuleTable.SetColumnTitleAlignment(i, HorizontalAlignment.Left);
            itemRuleTable.SetColumnCustomMinimumWidth(i, i == 3 ? 200 : 50);
            if (i < 3) itemRuleTable.SetColumnTitleTooltipText(i, "点击全选当前筛选结果，再次点击全部取消；不改变其他列。");
        }
        itemRuleTable.ColumnTitleClicked += (column, button) => { if (button == (long)MouseButton.Left) ToggleItemRuleColumn((int)column); };
        itemRuleTable.AddThemeIconOverride("checked", checkedIcon); itemRuleTable.AddThemeIconOverride("unchecked", uncheckedIcon);
        itemRuleTable.AddThemeConstantOverride("v_separation", 2);
        itemRuleTable.AddThemeConstantOverride("indent", 0);
        itemRuleTable.ItemEdited += () =>
        {
            var row = itemRuleTable.GetEdited(); var column = itemRuleTable.GetEditedColumn();
            if (row == null || column is < 0 or > 2) return;
            SaveItemRule(row);
            recycleRejected.Clear(); SettingsChanged();
        };
    }

    private void SaveItemRule(TreeItem row)
    {
        var actions = ItemActions.None;
        for (var column = 0; column < 3; column++) if (row.IsChecked(column)) actions |= (ItemActions)(1 << column);
        itemRuleDraft[row.GetMetadata(3).AsString()] = actions;
    }

    private void ToggleItemRuleColumn(int column)
    {
        if (column is < 0 or > 2) return;
        var rows = new List<TreeItem>();
        for (var row = itemRuleTable.GetRoot()?.GetFirstChild(); row != null; row = row.GetNext()) rows.Add(row);
        if (rows.Count == 0) return;
        var enabled = rows.Any(row => !row.IsChecked(column));
        foreach (var row in rows) { row.SetChecked(column, enabled); SaveItemRule(row); }
        recycleRejected.Clear(); SettingsChanged();
    }

    private void RefreshEquipmentRecycleSettings()
    {
        recycleWeakerEquipment.Disabled = recycleOtherClassEquipment.Disabled = !autoSell.ButtonPressed;
        recycleEquipmentQuality.Disabled = !recycleEquipmentQualityProtection.ButtonPressed;
    }

    private void FillItemRuleRows()
    {
        if (itemRuleTable == null) return;
        var owned = State.User?.Inventory.Concat(State.User.QuestInventory).Where(item => item?.Info != null).Select(item => item.ItemIndex).ToHashSet() ?? [];
        itemRuleTable.Clear();
        var root = itemRuleTable.CreateItem();
        var entries = Assets.ItemCatalog.Where(item => itemRuleOwnedOnly.ButtonPressed ? owned.Contains(item.Index) : !item.CatalogHidden);
        if (!itemRuleOwnedOnly.ButtonPressed) entries = entries.Prepend(new(0, "金币", ItemType.Nothing));
        foreach (var item in entries.Where(item => !string.IsNullOrWhiteSpace(item.Name) && item.Name.Contains(itemRuleSearch.Text.Trim(), StringComparison.OrdinalIgnoreCase))
            .DistinctBy(item => item.RuleName.Length > 0 ? ItemNames.RuleKey(item.RuleName) : item.Name).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
        {
            var row = itemRuleTable.CreateItem(root);
            var key = item.RuleName.Length > 0 ? ItemNames.RuleKey(item.RuleName) : item.Name;
            var flags = itemRuleDraft.GetValueOrDefault(key, item.RuleName.Length > 0 ? preferences.ForItemRule(item.RuleName) : preferences.ForItem(item.Name));
            for (var column = 0; column < 3; column++)
            {
                row.SetCellMode(column, TreeItem.TreeCellMode.Check); row.SetEditable(column, true);
                row.SetChecked(column, flags.HasFlag((ItemActions)(1 << column)));
                row.SetTextAlignment(column, HorizontalAlignment.Center);
            }
            row.SetText(3, item.Name); row.SetTooltipText(3, item.Name); row.SetMetadata(3, key);
        }
    }
}
