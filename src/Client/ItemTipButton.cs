using Godot;
using Crystal.Native;

public partial class ItemIconRect : TextureRect
{
    public ResourceCache Assets = null!;
    public ItemInfo Info = null!;
    public override void _Process(double delta)
    {
        if (Texture == null) Texture = Assets.ItemIcon(Info);
    }
}

public partial class ItemTipButton : Button
{
    public UserItem? Item;
    public bool ShowQualityTint;
    private double qualityRedraw;
    public Func<Control>? TooltipBuilder;
    internal ItemTooltip? OpenTooltip { get; private set; }

    private double hoverSeconds;
    public override string _GetTooltip(Vector2 atPosition) => TooltipBuilder == null ? TooltipText : "";

    public override void _Process(double delta)
    {
        if (ShowQualityTint && IsVisibleInTree() && Item?.Identified == true && Item.EquipmentQuality > EquipmentGrade.Normal)
        {
            qualityRedraw += delta;
            if (qualityRedraw >= .05) { qualityRedraw %= .05; QueueRedraw(); }
        }
        if (TooltipBuilder == null || !IsVisibleInTree() || !IsHovered()) { hoverSeconds = 0; return; }
        if (IsInstanceValid(OpenTooltip) && OpenTooltip!.IsVisibleInTree()) return;
        hoverSeconds += delta;
        if (hoverSeconds < .45) return;
        hoverSeconds = 0;
        if (TooltipBuilder() is not ItemTooltip tooltip) return;
        var root = GetViewport();
        if (root.GetNodeOrNull<ItemTooltip>("ItemTooltipScroll") is { } old) { root.RemoveChild(old); old.QueueFree(); }
        tooltip.SourceControl = this; tooltip.SourceItemId = Item?.UniqueID ?? 0;
        tooltip.ZIndex = 4095; tooltip.TopLevel = true;
        OpenTooltip = tooltip; root.AddChild(tooltip);
    }

    public override void _Draw()
    {
        if (Item?.Info?.IsEquipment != true) return;
        var colour = EquipmentAppraisal.Colour(Item);
        if (Item.EquipmentQuality > EquipmentGrade.Normal && Item.Identified)
        {
            var tint = new Color(colour.R / 255f, colour.G / 255f, colour.B / 255f);
            if (ShowQualityTint)
            {
                var clock = (float)(Time.GetTicksMsec() % 60000) / 1000 + Item.UniqueID % 97 * .031f;
                var pulse = .5f + .5f * Mathf.Sin(clock * 6);
                tint.A = .3f * (.8f + .2f * pulse);
                DrawRect(new Rect2(Vector2.One, Size - Vector2.One * 2), tint);
                DrawQualityGlow(tint, pulse);
            }
            else DrawRect(new Rect2(Vector2.One, Size - Vector2.One * 2), tint with { A = .8f }, false);
        }
        else if (EquipmentAppraisal.Pending(Item))
            DrawString(ThemeDB.FallbackFont, new Vector2(Size.X - 9, 10), "?", fontSize: 10, modulate: new Color("c5b99d"));
    }

    private void DrawQualityGlow(Color tint, float pulse)
    {
        var grade = (int)Item!.EquipmentQuality - (int)EquipmentGrade.Normal;
        var intensity = (.25f + grade * .14f) * (.35f + .65f * pulse);
        var border = new Rect2(Vector2.One, Size - Vector2.One * 2);
        DrawRect(border, tint with { A = intensity * .22f }, false, 2);
        DrawRect(border, tint.Lightened(.25f) with { A = intensity }, false, 1);
    }

    public override void _Input(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true } mouse || mouse.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown) ||
            !IsHovered() || !IsInstanceValid(OpenTooltip) || !OpenTooltip!.IsVisibleInTree()) return;
        var bar = OpenTooltip.GetVScrollBar();
        if (bar.MaxValue <= bar.Page) return;
        // 原生提示窗不接收鼠标，滚轮在物品格上处理，避免被视口关闭提示或传给背包列表。
        OpenTooltip.ScrollVertical += mouse.ButtonIndex == MouseButton.WheelDown ? 48 : -48;
        GetViewport().SetInputAsHandled();
    }
}

public partial class ItemTooltip : ScrollContainer
{
    internal const int MaximumHeight = 360;
    public Control? SourceControl;
    public ulong SourceItemId;
    public Func<int>? ContentRevision;
    public Action? RefreshContent;
    private int contentRevision = -1, stableFrames;
    private bool presented;
    private Vector2 measuredContent, measuredSize;
    private Rect2 anchorRect, viewportRect;
    private float opacity;
    private double outsideSeconds;

    public override void _Ready()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        MouseFilter = MouseFilterEnum.Stop;
        var bar = GetVScrollBar();
        bar.CustomMinimumSize = new Vector2(4, 0);
        bar.MouseDefaultCursorShape = CursorShape.PointingHand;
        using var empty = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8);
        var noArrow = ImageTexture.CreateFromImage(empty);
        foreach (var icon in new[] { "increment", "increment_highlight", "increment_pressed", "decrement", "decrement_highlight", "decrement_pressed" })
            bar.AddThemeIconOverride(icon, noArrow);
        foreach (var (state, colour) in new[] { ("scroll", "211c14"), ("grabber", "8e7750"), ("grabber_highlight", "bca06c"), ("grabber_pressed", "d5bb83") })
            bar.AddThemeStyleboxOverride(state, new StyleBoxFlat { BgColor = new Color(colour),
                ContentMarginLeft = 2, ContentMarginRight = 2, ContentMarginTop = state == "scroll" ? 0 : 9, ContentMarginBottom = state == "scroll" ? 0 : 9,
                CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2, CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2 });
        GetChild<Control>(0).MinimumSizeChanged += FitHeight;
        FitHeight();
        if (SourceControl != null) BeginLayout();
    }

    public override void _Process(double delta)
    {
        if (ContentRevision != null && ContentRevision() is var revision && revision != contentRevision)
        {
            // 战斗中的耐久回执也会改变库存修订号；更新内容时保留当前悬浮窗，避免反复淡出再淡入。
            contentRevision = revision; RefreshContent?.Invoke();
        }
        if (SourceControl == null) return;
        var valid = IsInstanceValid(SourceControl) && SourceControl.IsVisibleInTree() &&
            (SourceControl is not ItemTipButton button || (button.Item?.UniqueID ?? 0) == SourceItemId);
        if (!valid) { Fade(delta, false); return; }
        if (presented && (anchorRect != SourceControl.GetGlobalRect() || viewportRect != GetViewport().GetVisibleRect())) BeginLayout();
        if (!presented)
        {
            var content = GetChild<Control>(0).GetCombinedMinimumSize();
            if (content != measuredContent || Size != measuredSize)
            { measuredContent = content; measuredSize = Size; stableFrames = 0; return; }
            if (++stableFrames < 2) return;
            PositionNearItem(); presented = true;
            anchorRect = SourceControl.GetGlobalRect(); viewportRect = GetViewport().GetVisibleRect();
        }
        var mouse = GetViewport().GetMousePosition();
        if (GetTree().CurrentScene is Main main && GetWindow() == main.GetWindow()) mouse = main.ScreenPoint(mouse);
        // 两端保留窄交互边界，让鼠标缓慢跨过间隔时也不会关闭详情。
        if (anchorRect.Grow(6).HasPoint(mouse) || GetGlobalRect().Grow(6).HasPoint(mouse)) outsideSeconds = 0;
        else outsideSeconds += delta;
        Fade(delta, outsideSeconds < .12);
    }

    private void Fade(double delta, bool showing)
    {
        // 单帧素材上传或截图停顿不能跳过整段淡出。
        opacity = Mathf.MoveToward(opacity, showing ? 1 : 0, (float)Math.Min(delta, 1.0 / 30) / .12f);
        Modulate = new Color(1, 1, 1, opacity);
        if (!showing && opacity <= 0) QueueFree();
    }

    private void BeginLayout()
    {
        // 先稳定换行和尺寸，再在固定位置淡入，避免可见滑动。
        Modulate = new Color(1, 1, 1, 0); opacity = 0; presented = false; stableFrames = 0;
    }

    private void PositionNearItem()
    {
        var rect = SourceControl!.GetGlobalRect(); var bounds = GetViewport().GetVisibleRect();
        const float gap = 4;
        var nearBottom = rect.Position.Y > bounds.Position.Y + bounds.Size.Y * .65f;
        var position = nearBottom ? new Vector2(rect.Position.X, rect.Position.Y - gap - Size.Y) : new Vector2(rect.End.X + gap, rect.Position.Y);
        if (position.X + Size.X > bounds.End.X) position.X = rect.Position.X - gap - Size.X;
        if (position.Y + Size.Y > bounds.End.Y) position.Y = rect.Position.Y - gap - Size.Y;
        position.X = Math.Clamp(position.X, bounds.Position.X, Math.Max(bounds.Position.X, bounds.End.X - Size.X));
        position.Y = Math.Clamp(position.Y, bounds.Position.Y, Math.Max(bounds.Position.Y, bounds.End.Y - Size.Y));
        Position = position.Round();
    }

    private void FitHeight()
    {
        var content = GetChild<Control>(0).GetCombinedMinimumSize();
        var size = new Vector2(content.X + GetVScrollBar().GetCombinedMinimumSize().X, Math.Min(MaximumHeight, content.Y));
        if (CustomMinimumSize == size) return;
        CustomMinimumSize = size; Size = size;
    }
}
