using Godot;

public partial class ShopItemButton : ItemTipButton
{
    public bool Expandable;
    public bool Nested;
    private float DisclosureWidth => Mathf.Ceil(Math.Max(GetThemeFont("font").GetStringSize("＋", fontSize: GetThemeFontSize("font_size")).X,
        GetThemeFont("font").GetStringSize("－", fontSize: GetThemeFontSize("font_size")).X)) + 6;
    internal Rect2 IconFrame => new(4 + (Nested ? DisclosureWidth : 0), Mathf.Floor((Size.Y - 26) / 2), 26, 26);
    internal Rect2 DisclosureRect => new(IconFrame.End.X + 4, 0, DisclosureWidth - 6, Size.Y);
    public float TextInset => IconFrame.End.X + 4 + (Expandable ? DisclosureWidth : 0);
    private Texture2D? itemIcon;
    public Texture2D? ItemIcon
    {
        get => itemIcon;
        set { itemIcon = value; QueueRedraw(); }
    }

    public override void _Ready() => UpdateIndent();
    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged && IsInsideTree()) UpdateIndent();
    }
    private void UpdateIndent()
    {
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            if (HasThemeStyleboxOverride(state) && GetThemeStylebox(state) is { } style && style.ContentMarginLeft != TextInset) style.ContentMarginLeft = TextInset;
        QueueRedraw();
    }

    public override void _Draw()
    {
        base._Draw();
        if (Expandable)
        {
            var font = GetThemeFont("font"); var fontSize = GetThemeFontSize("font_size"); var symbol = ButtonPressed ? "－" : "＋";
            var position = new Vector2(DisclosureRect.Position.X + (DisclosureRect.Size.X - font.GetStringSize(symbol, fontSize: fontSize).X) / 2,
                (Size.Y - font.GetHeight(fontSize)) / 2 + font.GetAscent(fontSize));
            DrawString(font, position, symbol, fontSize: fontSize, modulate: GetThemeColor("font_color"));
        }
        var frame = IconFrame;
        DrawRect(frame, new Color("201e1a"));
        DrawRect(frame, new Color("78664a"), false);
        if (itemIcon == null) return;
        var size = itemIcon.GetSize();
        var fitted = size * Math.Min(24 / size.X, 24 / size.Y);
        DrawTextureRect(itemIcon, new Rect2(frame.GetCenter() - fitted / 2, fitted), false, Disabled ? new Color(1, 1, 1, .4f) : Colors.White);
    }
}
