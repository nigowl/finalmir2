using Godot;

namespace Crystal.Native;

internal static class FloatingStyle
{
    internal const int GameBorder = 4;

    public static StyleBoxTexture GameFrame(SpriteImage source, int padding = 12, bool filled = true, float opacity = .8f, bool square = false) => new()
    {
        Texture = OriginalArt.SimpleFrameSkin(source, opacity, square), DrawCenter = filled,
        TextureMarginLeft = 7, TextureMarginRight = 7, TextureMarginTop = 7, TextureMarginBottom = 7,
        ExpandMarginLeft = 3, ExpandMarginRight = 3, ExpandMarginTop = 3, ExpandMarginBottom = 3,
        ContentMarginLeft = padding, ContentMarginRight = padding, ContentMarginTop = padding, ContentMarginBottom = padding
    };

    public static StyleBoxFlat Frame(int padding = 6, bool filled = true) => new()
    {
        // 平面样式的阴影也铺在正文下，预扣其叠加量，保证实际仍透出20%底色。
        BgColor = new Color("17130f") with { A = 1 - .2f / .86f }, DrawCenter = filled, BorderColor = new Color("806c49"),
        BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
        CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
        ContentMarginLeft = padding, ContentMarginRight = padding, ContentMarginTop = padding, ContentMarginBottom = padding,
        ShadowColor = new Color(0, 0, 0, .14f), ShadowSize = 3, ShadowOffset = new Vector2(0, 1)
    };
}

public partial class FloatingShadow : Panel
{
    public Control Target = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var style = FloatingStyle.Frame(0, false);
        style.BorderWidthLeft = style.BorderWidthRight = style.BorderWidthTop = style.BorderWidthBottom = 0;
        style.CornerRadiusTopLeft = style.CornerRadiusTopRight = style.CornerRadiusBottomLeft = style.CornerRadiusBottomRight = 0;
        AddThemeStyleboxOverride("panel", style);
    }

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(Target) || Target.GetParent() != GetParent()) { QueueFree(); return; }
        Visible = Target.Visible; Position = Target.Position; Size = Target.Size; ZIndex = Target.ZIndex;
        // 阴影跟随真实窗口层级，独立于窗口自己的内容裁切。
        var index = Target.GetIndex() - (GetIndex() < Target.GetIndex() ? 1 : 0);
        if (GetIndex() != index) GetParent().MoveChild(this, index);
    }
}

public partial class FloatingDialogSections : Control
{
    private AcceptDialog dialog = null!;
    private StyleBoxTexture? frame;
    private int footerHeight = -1;
    internal float FooterY { get; private set; }

    public override void _Ready()
    {
        dialog = GetParent<AcceptDialog>(); MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 4090;
    }

    public override void _Process(double delta)
    {
        if (!dialog.Visible) return;
        var buttons = dialog.GetOkButton().GetParent<Control>();
        FooterY = (GetGlobalTransform().AffineInverse() * buttons.GetGlobalRect()).Position.Y - 6;
        frame ??= dialog.GetThemeStylebox("embedded_border", "Window") as StyleBoxTexture;
        if (frame != null)
        {
            var bottom = buttons.IsVisibleInTree() ? (int)Math.Ceiling(dialog.Size.Y - Position.Y - FooterY + frame.ExpandMarginBottom) : 7;
            if (footerHeight != bottom)
            {
                footerHeight = bottom;
                var top = (int)frame.ExpandMarginTop;
                using var source = frame.Texture.GetImage();
                using var pixels = Image.CreateEmpty(source.GetWidth(), top + bottom + 1, false, Image.Format.Rgba8);
                // 头尾放在九宫格固定区，正文单独伸展；不在文字和按钮之上盖不透明色块。
                for (var y = 0; y < pixels.GetHeight(); y++)
                for (var x = 0; x < pixels.GetWidth(); x++)
                {
                    var pixel = source.GetPixel(x, y < 7 ? y : y >= pixels.GetHeight() - 7 ? source.GetHeight() - pixels.GetHeight() + y : 12);
                    if (x >= 7 && x < pixels.GetWidth() - 7 && y >= 7 && y < pixels.GetHeight() - 7 && y != top) pixel.A = 1;
                    pixels.SetPixel(x, y, pixel);
                }
                var style = (StyleBoxTexture)frame.Duplicate(); style.Texture = ImageTexture.CreateFromImage(pixels);
                style.TextureMarginTop = top; style.TextureMarginBottom = bottom;
                dialog.AddThemeStyleboxOverride("embedded_border", style); dialog.AddThemeStyleboxOverride("embedded_unfocused_border", style);
            }
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        var buttons = dialog.GetOkButton().GetParent<Control>();
        if (!buttons.IsVisibleInTree()) return;
        // 头部位于嵌入窗口标题区，底线跟随原按钮容器，不猜测各弹窗高度。
        FooterY = (GetGlobalTransform().AffineInverse() * buttons.GetGlobalRect()).Position.Y - 6;
        var colour = new Color("68583b");
        DrawLine(new Vector2(-Position.X, -Position.Y + .5f), new Vector2(dialog.Size.X - Position.X, -Position.Y + .5f), colour);
        if (FooterY > 16) DrawLine(new Vector2(-Position.X, FooterY + .5f), new Vector2(dialog.Size.X - Position.X, FooterY + .5f), colour);
    }
}
