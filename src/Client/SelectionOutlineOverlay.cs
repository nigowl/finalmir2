using Godot;

namespace Crystal.Native;

public partial class SelectionOutlineOverlay : Control
{
    private readonly List<BaseButton> buttons = [];
    private readonly List<Tree> trees = [];
    private readonly List<ItemList> lists = [];
    private readonly List<TabBar> tabs = [];
    private double elapsed;
    private float pulse;

    public void Register(Node node)
    {
        if (node is CheckBox or LinkButton || node.HasMeta("text_link")) return;
        if (node is BaseButton button && !buttons.Contains(button))
        {
            buttons.Add(button);
            button.Draw += () =>
            {
                if (button is Button link && link.ThemeTypeVariation == "GameTab")
                {
                    if (link.IsPressed() || link.IsHovered()) DrawTabUnderline(link, new Rect2(Vector2.Zero, link.Size), link.Text, link.IsPressed());
                    return;
                }
                if (!IsPlainSelection(button) && (button.IsPressed() || button.IsHovered())) DrawFrame(button, new Rect2(Vector2.Zero, button.Size), button.IsPressed() ? pulse : 0);
            };
        }
        else if (node is Tree tree && !trees.Contains(tree))
        {
            trees.Add(tree);
            tree.Draw += () =>
            {
                for (var item = tree.GetNextSelected(null); item != null; item = tree.GetNextSelected(item))
                    DrawFrame(tree, tree.GetItemAreaRect(item).Intersection(new Rect2(Vector2.Zero, tree.Size)), pulse);
            };
        }
        else if (node is ItemList list && !lists.Contains(list))
        {
            lists.Add(list);
            list.Draw += () =>
            {
                foreach (var index in list.GetSelectedItems())
                    DrawFrame(list, list.GetItemRect(index, true).Intersection(new Rect2(Vector2.Zero, list.Size)), pulse);
            };
        }
        else if (node is TabBar tab && !tabs.Contains(tab))
        {
            tabs.Add(tab);
            tab.Draw += () =>
            {
                for (var index = 0; index < tab.TabCount; index++)
                    if (index == tab.CurrentTab || tab.GetTabRect(index).HasPoint(tab.GetLocalMousePosition()))
                        DrawTabUnderline(tab, tab.GetTabRect(index), tab.GetTabTitle(index), index == tab.CurrentTab);
            };
        }
    }

    private static bool IsPlainSelection(BaseButton button) => button.ThemeTypeVariation.ToString() is "GameTab" or "GameChatTab" || button.HasMeta("no_selection_outline");
    public bool HasDashedSelection(BaseButton button) => buttons.Contains(button) && !IsPlainSelection(button) && button.IsPressed();
    public bool HasDashedSelection(TabBar tab) => false;
    public bool HasDashedSelection(Tree tree, TreeItem item) => trees.Contains(tree) && item.IsSelected(0);
    public bool HasDashedSelection(ItemList list, int index) => lists.Contains(list) && list.IsSelected(index);

    public override void _Process(double delta)
    {
        elapsed += delta;
        pulse = .5f + .5f * Mathf.Sin((float)elapsed * 3.2f);
        buttons.RemoveAll(button => !GodotObject.IsInstanceValid(button));
        trees.RemoveAll(tree => !GodotObject.IsInstanceValid(tree));
        lists.RemoveAll(list => !GodotObject.IsInstanceValid(list));
        tabs.RemoveAll(tab => !GodotObject.IsInstanceValid(tab));
        foreach (var button in buttons) if (button.IsVisibleInTree() && (button.IsPressed() || button.IsHovered())) button.QueueRedraw();
        foreach (var tree in trees) if (tree.IsVisibleInTree() && tree.GetNextSelected(null) != null) tree.QueueRedraw();
        foreach (var list in lists) if (list.IsVisibleInTree() && list.GetSelectedItems().Length > 0) list.QueueRedraw();
        foreach (var tab in tabs) if (tab.IsVisibleInTree() && tab.CurrentTab >= 0) tab.QueueRedraw();
    }

    // 在原控件自己的绘制层补边框，滚动裁切和其他窗口遮挡仍由原场景树处理。
    private static void DrawTabUnderline(Control control, Rect2 rect, string text, bool selected)
    {
        var font = control.GetThemeFont("font"); var size = control.GetThemeFontSize("font_size");
        var width = Math.Min(font.GetStringSize(text, fontSize: size).X, rect.Size.X - 16);
        var x = rect.Position.X + (rect.Size.X - width) / 2;
        var originalHeight = rect.Size.Y - 5;
        var y = rect.Position.Y + Math.Min(originalHeight - 2, Mathf.Round((originalHeight - font.GetHeight(size)) / 2 + font.GetAscent(size) + 2)) + 5;
        control.DrawLine(new Vector2(x, y), new Vector2(x + width, y), new Color(selected ? "ffe3a1" : "fff1ad"), 2);
    }

    internal static void DrawFrame(CanvasItem canvas, Rect2 rect, float pulse)
    {
        if (rect.Size.X < 4 || rect.Size.Y < 4) return;
        rect = new Rect2(rect.Position + Vector2.One * 1.5f, rect.Size - Vector2.One * 3);
        var color = new Color("e9c76f") with { A = .68f + .26f * pulse };
        var width = 1f + .8f * pulse; var end = rect.End;
        canvas.DrawDashedLine(rect.Position, new Vector2(end.X, rect.Position.Y), color, width, 4, true, false);
        canvas.DrawDashedLine(new Vector2(end.X, rect.Position.Y), end, color, width, 4, true, false);
        canvas.DrawDashedLine(end, new Vector2(rect.Position.X, end.Y), color, width, 4, true, false);
        canvas.DrawDashedLine(new Vector2(rect.Position.X, end.Y), rect.Position, color, width, 4, true, false);
    }

    internal static StyleBoxTexture MenuStyle()
    {
        using var image = new Image();
        image.LoadSvgFromString("<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16'><rect x='1' y='1' width='14' height='14' fill='none' stroke='#e9c76f' stroke-width='1.5' stroke-dasharray='4 4'/></svg>");
        return new StyleBoxTexture { Texture = ImageTexture.CreateFromImage(image), DrawCenter = false,
            AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.Tile, AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Tile,
            TextureMarginLeft = 4, TextureMarginRight = 4, TextureMarginTop = 4, TextureMarginBottom = 4,
            ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 2, ContentMarginBottom = 2 };
    }
}
