using Godot;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifySelectionStyles()
    {
        stage = "unified dashed selection without background fill";
        var outlines = (SelectionOutlineOverlay)Client.FindChild("ClientSelectionOutlines", true, false);
        foreach (var type in new[] { "Button", "OptionButton", "GameChatTab", "HeroHudButton", "HeroHudMode" })
        {
            var normal = (StyleBoxTexture)Client.Theme.GetStylebox("normal", type);
            foreach (var state in new[] { "hover", "pressed", "hover_pressed" })
            {
                var selected = (StyleBoxTexture)Client.Theme.GetStylebox(state, type);
                if (type is not ("GameChatTab" or "HeroHudButton" or "HeroHudMode") && selected.Texture != normal.Texture || selected.ModulateColor != normal.ModulateColor || selected.GetMinimumSize() != normal.GetMinimumSize())
                    throw new Exception($"{type}/{state}选中时仍更换底色或内边距。");
            }
        }
        foreach (var type in new[] { "Tree", "ItemList" })
        foreach (var state in new[] { "selected", "selected_focus", "cursor", "cursor_unfocused", "hovered_selected", "hovered_selected_focus" })
            if (Client.Theme.GetStylebox(state, type) is not StyleBoxEmpty) throw new Exception($"{type}/{state}仍有独立选中背景。");
        foreach (var type in new[] { "PopupMenu", "GameOptionPopup" })
        {
            if (Client.Theme.GetStylebox("hover", type) is not StyleBoxTexture { DrawCenter: false } menu)
                throw new Exception("下拉菜单没有使用透明中心的虚线框。");
            using var texture = menu.Texture.GetImage();
            if (texture.GetPixel(8, 8).A != 0) throw new Exception("菜单选中背景仍不透明。");
        }
        var sample = new Button { Name = "SelectionStyleSample", Position = new Vector2(500, 160), Size = new Vector2(156, 36),
            ToggleMode = true, FocusMode = Control.FocusModeEnum.None, ZIndex = 4090 };
        Client.AddChild(sample);
        try
        {
            await MoveMouse(new Vector2(680, 400));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var normal = SelectionPixels(sample);
            var bounds = sample.GetRect(); sample.ButtonPressed = true;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var selected = SelectionPixels(sample);
            if (!outlines.HasDashedSelection(sample) || sample.GetRect() != bounds) throw new Exception("选中虚线框缺失或改变控件布局。");
            var changed = 0; var unchanged = 0;
            for (var y = 0; y < selected.GetHeight(); y++)
            for (var x = 0; x < selected.GetWidth(); x++)
            {
                var inset = Math.Min(Math.Min(x, selected.GetWidth() - 1 - x), Math.Min(y, selected.GetHeight() - 1 - y));
                var differs = selected.GetPixel(x, y) != normal.GetPixel(x, y);
                if (inset >= 10 && differs) throw new Exception("真实选中像素改变了控件中部底色。");
                if (inset >= 8) continue;
                if (differs) changed++; else unchanged++;
            }
            if (changed < 20 || unchanged < 20) throw new Exception("真实选中边缘未形成有间隔的虚线框。");
            await Screenshot("selection-style-sample");
        }
        finally { Client.RemoveChild(sample); sample.QueueFree(); }
        var list = new ItemList { Name = "SelectionStyleList", Position = new Vector2(500, 220), Size = new Vector2(180, 100), ZIndex = 4090 };
        var tree = new Tree { Name = "SelectionStyleTree", Position = new Vector2(700, 220), Size = new Vector2(180, 100), HideRoot = true, ZIndex = 4090 };
        Client.AddChild(list); Client.AddChild(tree);
        try
        {
            var root = tree.CreateItem(); var selectedRow = tree.CreateItem(root); selectedRow.SetText(0, "已选条目");
            tree.CreateItem(root).SetText(0, "普通条目"); selectedRow.Select(0);
            list.AddItem("已选条目"); list.AddItem("普通条目"); list.Select(0);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!outlines.HasDashedSelection(tree, selectedRow) || !outlines.HasDashedSelection(list, 0))
                throw new Exception("原生树/名单的真实选择没有接入统一虚线框。");
            await Screenshot("selection-style-lists");
        }
        finally { Client.RemoveChild(list); list.QueueFree(); Client.RemoveChild(tree); tree.QueueFree(); }
        var equipment = GameArt("关闭角色").GetParent<Control>();
        var previous = equipment.Visible;
        try
        {
            equipment.Show();
            var tabs = equipment.GetChildren().OfType<OriginalButton>().Where(button => button.ToggleMode).OrderBy(button => button.Position.X).Cast<Button>().ToArray();
            await VerifyTabMouseStates(tabs);
            var settings = SettingsPanel();
            var nativeTabs = settings.GetChildren().OfType<TabContainer>().Single().GetTabBar();
            if (outlines.HasDashedSelection(nativeTabs) || nativeTabs.GetThemeStylebox("tab_selected") is not StyleBoxEmpty || nativeTabs.GetThemeStylebox("tab_unselected") is not StyleBoxEmpty)
                throw new Exception("原生设置页签仍有虚线选中框，或没有使用透明文字链接。");
            await Screenshot("selection-style-settings"); CloseSettingsPanel(settings);
        }
        finally { equipment.Visible = previous; }
        GD.Print("PASS native selection: shared dashed outline, identical selected background/padding, actual border gaps, original/native tabs and transparent menu/list selection.");
    }

    private Image SelectionPixels(Control control)
    {
        using var frame = GetViewport().GetTexture().GetImage();
        var scale = (Vector2)frame.GetSize() / GetWindow().ContentScaleSize;
        var rect = control.GetGlobalRect();
        return frame.GetRegion(new Rect2I((Vector2I)(rect.Position * scale).Round(), (Vector2I)(rect.Size * scale).Round()));
    }
}
