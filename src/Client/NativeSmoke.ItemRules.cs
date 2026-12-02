using Godot;
using System.Text.Json;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyItemRuleColumns()
    {
        stage = "item rule column bulk selection";
        var original = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(WindowField<ClientPreferences>("preferences")))!;
        var assets = ServiceAssets();
        try
        {
            var panel = SettingsPanel(); WindowField<TabContainer>("settingsTabs").CurrentTab = 5;
            WindowField<CheckBox>("autoSell").ButtonPressed = false; WindowCall("SaveSettings");
            var table = WindowField<Tree>("itemRuleTable"); var search = WindowField<LineEdit>("itemRuleSearch");
            var owned = WindowField<CheckBox>("itemRuleOwnedOnly"); owned.ButtonPressed = false; search.Text = "";
            WindowCall("FillItemRuleRows");
            void Search(string value) { search.Text = value; search.EmitSignal(LineEdit.SignalName.TextChanged, value); }
            List<TreeItem> Rows()
            {
                var result = new List<TreeItem>();
                for (var row = table.GetRoot().GetFirstChild(); row != null; row = row.GetNext()) result.Add(row);
                return result;
            }
            async Task Header(int column, MouseButton button = MouseButton.Left)
            {
                var x = Enumerable.Range(0, column).Sum(table.GetColumnWidth) + table.GetColumnWidth(column) / 2;
                var point = table.GlobalPosition + new Vector2(x, 8); await MoveMouse(point);
                MouseButtonAt(point, true, button); MouseButtonAt(point, false, button);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            Dictionary<string, ItemActions> Draft() => new(WindowField<Dictionary<string, ItemActions>>("itemRuleDraft"));
            var rows = Rows(); if (rows.Count < 1000) throw new Exception("批量选择没有完整目录。");
            for (var column = 0; column < 3; column++)
            {
                rows[0].SetChecked(column, false); rows[1].SetChecked(column, true);
                WindowCall("SaveItemRule", rows[0]); WindowCall("SaveItemRule", rows[1]);
                var beforeDraft = Draft(); var mask = (ItemActions)(1 << column);
                var before = rows.ToDictionary(row => row.GetMetadata(3).AsString(), row => Enumerable.Range(0, 3)
                    .Where(row.IsChecked).Aggregate(ItemActions.None, (flags, index) => flags | (ItemActions)(1 << index)));
                await Header(column, MouseButton.Right);
                if (Draft().Any(pair => beforeDraft.GetValueOrDefault(pair.Key) != pair.Value)) throw new Exception("右键误改物品列。");
                await Header(column);
                var selected = Draft();
                if (rows.Any(row => !row.IsChecked(column) || (selected[row.GetMetadata(3).AsString()] & ~mask) != (before[row.GetMetadata(3).AsString()] & ~mask)))
                    throw new Exception("混合列未全选、漏掉滚动外行或改变其他列。");
                await Header(column);
                if (rows.Any(row => row.IsChecked(column))) throw new Exception("再次点击表头没有全部取消。");
            }
            Search("轮换试炼"); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var visible = Rows().Select(row => row.GetMetadata(3).AsString()).ToHashSet(); var hiddenBefore = Draft();
            if (visible.Count != 2) throw new Exception($"模糊筛选样本不完整：{visible.Count}。");
            await Header(1);
            if (Rows().Any(row => !row.IsChecked(1)) || Draft().Any(pair => !visible.Contains(pair.Key) && pair.Value != hiddenBefore[pair.Key]))
                throw new Exception("筛选列操作影响隐藏物品或漏选当前结果。");
            Search(""); owned.ButtonPressed = true; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            visible = Rows().Select(row => row.GetMetadata(3).AsString()).ToHashSet(); hiddenBefore = Draft(); await Header(0);
            if (Rows().Any(row => !row.IsChecked(0)) || Draft().Any(pair => !visible.Contains(pair.Key) && pair.Value != hiddenBefore[pair.Key]))
                throw new Exception("仅背包筛选没有保留隐藏规则。");
            await Screenshot("item-rule-columns");
            Search("没有任何匹配的物品测试"); var emptyBefore = Draft(); await Header(2);
            if (Rows().Count != 0 || Draft().Count != emptyBefore.Count || Draft().Any(pair => pair.Value != emptyBefore[pair.Key]))
                throw new Exception("空列表表头改变规则。");
            var expected = Draft(); WindowCall("CloseSettings"); WindowCall("OpenSettings");
            var saved = JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(WindowField<string>("settingsFile")))!;
            if (saved.AutoSell || expected.Any(pair => saved.ItemRules.GetValueOrDefault(pair.Key) != pair.Value) || ServiceAssets() != assets)
                throw new Exception("批量规则未自动保存重开或改变了角色资产。");
            GD.Print("PASS native item rule columns: actual left/right title clicks, mixed/all/none across full catalog, independent columns, search/owned/empty filters, persistence/reopen and unchanged assets.");
        }
        finally
        {
            WindowField<Godot.Timer>("settingsSaveTimer").Stop(); WindowCall("PersistSettings", original);
            WindowCall("OpenSettings"); WindowCall("CloseSettings");
        }
    }

    private async Task VerifyEquipmentSlots()
    {
        stage = "player and hero ring/bracelet rotation over original TCP";
        var preferences = WindowField<ClientPreferences>("preferences"); preferences.AutoSell = false;
        string Assets() => JsonSerializer.Serialize(new { State.User!.Gold, Items = State.User.Inventory.Concat(State.User.QuestInventory)
            .Concat(State.User.Equipment).Concat(State.Hero!.Equipment).Where(item => item != null).OrderBy(item => item.UniqueID).Select(item =>
            { using var memory = new MemoryStream(); using var writer = new BinaryWriter(memory); item.Save(writer); return Convert.ToBase64String(memory.ToArray()); }) });
        var before = Assets();
        foreach (var hero in new[] { false, true })
        {
            WindowCall("CloseEquipment"); if (hero) WindowCall("ToggleHeroWindow");
            var subject = hero ? State.Hero! : State.User!; var grid = hero ? MirGridType.HeroInventory : MirGridType.Inventory;
            foreach (var type in new[] { ItemType.Ring, ItemType.Bracelet })
            {
                var slots = ItemPresentation.Slots(type);
                foreach (var slot in slots)
                {
                    if (subject.Equipment[slot] is not { } worn) continue;
                    packets.RemoveAll(packet => packet is S.RemoveItem); WindowCall("RemoveEquipment", slot);
                    await Until(() => packets.OfType<S.RemoveItem>().Any(packet => packet.UniqueID == worn.UniqueID && packet.Success));
                }
                for (var step = 0; step < 6; step++)
                {
                    stage = $"equipment rotation hero={hero}, type={type}, step={step}";
                    var target = slots[step % 2]; var other = slots[(step + 1) % 2]; var kept = subject.Equipment[other]?.UniqueID;
                    var item = State.User!.Inventory.First(item => item?.Info.Name == (type == ItemType.Ring ? "轮换试炼戒" : "轮换试炼镯"));
                    await MoveMouse(new Vector2(100, 100));
                    await Until(() => GetViewport().GetNodeOrNull<ItemTooltip>("ItemTooltipScroll") == null);
                    packets.RemoveAll(packet => packet is S.EquipItem); await DoubleClickBag(item.UniqueID);
                    await Until(() => packets.OfType<S.EquipItem>().Any(packet => packet.Grid == grid && packet.UniqueID == item.UniqueID));
                    var result = packets.OfType<S.EquipItem>().Last(packet => packet.Grid == grid && packet.UniqueID == item.UniqueID);
                    if (!result.Success || result.To != target || subject.Equipment[target]?.UniqueID != item.UniqueID || subject.Equipment[other]?.UniqueID != kept)
                        throw new Exception($"双槽未轮换或影响另一侧：hero={hero}, type={type}, step={step}, to={result.To}。");
                    if (type == ItemType.Ring && step == 2)
                    {
                        var refused = State.User.Inventory.Single(item => item?.Info.Name == "轮换拒绝试炼戒");
                        await MoveMouse(new Vector2(100, 100));
                        await Until(() => GetViewport().GetNodeOrNull<ItemTooltip>("ItemTooltipScroll") == null);
                        packets.RemoveAll(packet => packet is S.EquipItem); await DoubleClickBag(refused.UniqueID);
                        await Until(() => packets.OfType<S.EquipItem>().Any(packet => packet.UniqueID == refused.UniqueID));
                        if (packets.OfType<S.EquipItem>().Last().Success) throw new Exception("职业拒绝装备被穿戴。");
                    }
                    if (Assets() != before) throw new Exception("轮换穿戴/拒绝改变编号、数量、属性或金币。");
                }
            }
        }
        await Screenshot("equipment-slot-rotation"); WindowCall("CloseEquipment");
        File.WriteAllText(Argument("--services-record"), ServiceAssets());
        GD.Print("PASS native equipment slots: 24 actual bag double-click equips, player/hero and ring/bracelet independent rotation, empty slots, rejected equips retain order, other slot unchanged and exact item/gold conservation.");
    }
}
