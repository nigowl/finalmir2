using Godot;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyShopDisclosure()
    {
        stage = "NPC trailing disclosure and adaptive child indentation";
        WindowField<Control>("equipment").Hide(); var before = WindowAssets();
        var infos = State.Items.Values.Where(info => info.Image > 0).DistinctBy(info => info.FriendlyName).Take(2).ToArray();
        UserItem Sample(int i, ulong id) => new(infos[i]) { UniqueID = id, Count = 1, CurrentDura = infos[i].Durability, MaxDura = infos[i].Durability };
        Client.RenderGoods(new S.NPCGoods { List = [Sample(0, 900001), Sample(1, 900002), Sample(1, 900003)], Rate = 1, Type = PanelType.Buy });
        var goods = WindowField<VBoxContainer>("npcGoods");
        var header = goods.GetChildren().OfType<ShopItemButton>().Single(button => button.Expandable);
        var single = goods.GetChildren().OfType<ShopItemButton>().Single(button => !button.Expandable);
        await ClickSelectionControl(header);
        await Until(() => goods.FindChildren("*", "Button", true, false).OfType<ShopItemButton>().All(button => button.ItemIcon != null));
        void Check(ShopItemButton button)
        {
            if (button.IconFrame.Size != new Vector2(26, 26) || button.Icon != null || button.Size.X <= button.TextInset ||
                new[] { "normal", "hover", "pressed", "disabled" }.Any(state => Math.Abs(button.GetThemeStylebox(state).ContentMarginLeft - button.TextInset) > .1f) ||
                button.Expandable && (button.DisclosureRect.Position.X <= button.IconFrame.End.X || button.TextInset <= button.DisclosureRect.End.X))
                throw new Exception("图标/展开符号/正文重叠，或状态缩进不一致。");
        }
        var nested = goods.FindChildren("*", "Button", true, false).OfType<ShopItemButton>().Where(button => button.Nested).ToArray();
        if (nested.Length != 2 || !header.ButtonPressed || single.TextInset >= header.TextInset || nested.Any(button => button.TextInset != header.TextInset || button.IconFrame.Position.X <= header.IconFrame.Position.X))
            throw new Exception("单件保留了无用展开空位，或子商品未按符号宽度缩进对齐。");
        foreach (var button in goods.FindChildren("*", "Button", true, false).OfType<ShopItemButton>()) Check(button);
        var original = header.TextInset; var fontSize = header.GetThemeFontSize("font_size");
        foreach (var button in nested.Prepend(header)) button.AddThemeFontSizeOverride("font_size", fontSize + 4);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (header.TextInset <= original || nested.Any(button => button.TextInset != header.TextInset)) throw new Exception("缩进仍为固定像素，未适应实际符号字号。");
        foreach (var button in nested.Prepend(header)) { Check(button); button.AddThemeFontSizeOverride("font_size", fontSize); }
        await Screenshot("npc-icon-then-expand-adaptive-indent");
        await ClickSelectionControl(header);
        if (nested.Any(button => button.IsVisibleInTree())) throw new Exception("NPC折叠未隐藏子商品。");
        WindowField<Control>("npc").Hide();
        stage = "all real mall categories trailing disclosure and quantities";
        WindowCall("TogglePublicShop"); await Until(() => State.PublicShop != null && State.PublicShop.Items.All(entry => State.Items.ContainsKey(entry.ItemIndex)));
        var captured = false; var categories = 0; var groups = 0; var variants = 0;
        foreach (var category in State.PublicShop!.Items.Select(item => item.Category).Distinct())
        {
            categories++; SetWindowField("publicShopCategory", category); WindowCall("RenderPublicShop");
            var rows = WindowField<VBoxContainer>("publicShopRows");
            var headers = rows.GetChildren().OfType<ShopItemButton>().ToArray();
            foreach (var group in headers) { group.ButtonPressed = true; groups++; }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            foreach (var button in rows.FindChildren("*", "Button", true, false).OfType<ShopItemButton>()) { Check(button); variants++; }
            foreach (var group in headers)
            {
                var children = rows.GetChild(group.GetIndex() + 1).FindChildren("*", "Button", true, false).OfType<ShopItemButton>().ToArray();
                if (children.Length < 2 || children.Any(button => !button.Nested || button.TextInset != group.TextInset)) throw new Exception("商城子商品的缩进未和所属分组自适应对齐。");
            }
            foreach (var row in rows.FindChildren("PublicShopVariant", "HBoxContainer", true, false).OfType<HBoxContainer>())
                if (row.GetChild<Control>(1).GlobalPosition.X < row.GetChild<Control>(0).GetGlobalRect().End.X) throw new Exception("商城数量按钮覆盖商品正文。");
            if (!captured && headers.Length > 0) { await Screenshot("mall-icon-then-expand-adaptive-indent"); captured = true; }
        }
        if (!captured || groups == 0 || categories == 0 || WindowAssets() != before) throw new Exception("商城未覆盖真实分组，或只读展开改变了资产。");
        WindowCall("ClosePublicShop");
        GD.Print($"PASS real NPC collapse/expand/font-adaptive indent and {categories} mall categories/{groups} groups/{variants} rows, icon then +/- then aligned text, quantities and assets retained.");
    }
}
