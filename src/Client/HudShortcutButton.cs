using Godot;

public partial class HudShortcutButton : OriginalButton
{
    private readonly Texture2D?[] skins = new Texture2D?[3];
    private string skinVersion = "";

    public override void _Draw()
    {
        if (skinVersion != Assets.Version)
        {
            foreach (var skin in skins) skin?.Dispose();
            Array.Clear(skins); skinVersion = Assets.Version;
        }
        var state = IsPressed() ? 2 : IsHovered() ? 1 : 0;
        if (skins[state] == null && Assets.Sprite("Prguse", 1906 + state) is { } frame)
        {
            using var background = frame.Texture.GetImage();
            using var skin = Image.CreateEmpty(20, 20, false, Image.Format.Rgba8);
            // 保留右侧按钮完整金属外框，内部用两侧原蓝色渐变还原无图案底，再绘制独立银白徽记。
            for (var y = 0; y < 20; y++) for (var x = 0; x < 20; x++)
                skin.SetPixel(x, y, x < 3 || x >= 17 || y < 3 || y >= 17 ? background.GetPixel(x, y) :
                    background.GetPixel(2, y).Lerp(background.GetPixel(17, y), (x - 2) / 15f));
            using var icon = new Image();
            icon.LoadSvgFromString("<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16'><defs><linearGradient id='silver' x2='0.4' y2='1'><stop stop-color='#fff9e6'/><stop offset='.45' stop-color='#dbe8f4'/><stop offset='1' stop-color='#718ba8'/></linearGradient></defs><g fill='url(#silver)' stroke='#1b2c40' stroke-width='.65' stroke-linejoin='round'>" + Glyph(Name.ToString()) + "</g></svg>");
            skin.BlendRect(icon, new Rect2I(0, 0, 16, 16), new Vector2I(2, 2));
            skins[state] = ImageTexture.CreateFromImage(skin);
        }
        // 右侧的金边烘焙在HUD底图，不在20px图标帧内；连同同一24px外框一起复用。
        if (Assets.Sprite("Prguse", 1) is { } hud)
            DrawTextureRectRegion(hud.Texture, new Rect2(-2, -2, 24, 24), new Rect2(903, 74, 24, 24));
        if (skins[state] is { } texture) DrawTexture(texture, Vector2.Zero, Disabled ? new Color(1, 1, 1, .4f) : Colors.White);
    }

    private static string Glyph(string name) => name switch
    {
        "MountShortcut" => "<path d='M2 14V8L5 6L7 2L12 1L14 5L12 7L10 5L8 8L9 14H6L5 10L4 14Z'/><path d='M8 3L7 6M10.5 3.5H11' fill='none' stroke='#233c55' stroke-width='.8'/>",
        "GroupShortcut" => "<circle cx='3.5' cy='5.5' r='1.8'/><circle cx='12.5' cy='5.5' r='1.8'/><path d='M1 9Q3.5 7 6 9V13H1ZM10 9Q12.5 7 15 9V13H10Z'/><circle cx='8' cy='4' r='2.2'/><path d='M4.5 9Q8 6.5 11.5 9L12 14H4Z'/><path d='M6 9L6.5 13M10 9L9.5 13' fill='none' stroke='#f1eddd' stroke-width='.6'/>",
        "GuildShortcut" => "<path d='M2.5 2L8 1L13.5 2V8Q13 12 8 15Q3 12 2.5 8Z' stroke='#c9ba8b'/><path d='M5 5V10H11V5H9V7H7V5ZM7 10V12H9V10Z' fill='#36516e' stroke='#ece8d3' stroke-width='.5'/>",
        "FriendShortcut" => "<circle cx='6' cy='4.5' r='2.4'/><path d='M2 10Q6 7 10 10L10.5 14H1.5Z'/><path d='M12.5 5V11M9.5 8H15.5' fill='none' stroke='#14283b' stroke-width='3'/><path d='M12.5 5V11M9.5 8H15.5' fill='none' stroke='#f3e8bf' stroke-width='1.5'/>",
        _ => "<path d='M1.5 3.5H14.5V12.5H1.5Z'/><path d='M2 12L6.5 8M14 12L9.5 8' fill='none' stroke='#607d9b' stroke-width='.8'/><path d='M1.5 4L8 9L14.5 4' fill='none' stroke='#2b4059' stroke-width='1'/><path d='M2 3.5L8 7.5L14 3.5' fill='none' stroke='#fff7dc' stroke-width='.75'/><circle cx='8' cy='8.5' r='1.1' fill='#b99d61' stroke='#ead7a2' stroke-width='.5'/>"
    };

    public override void _ExitTree()
    {
        foreach (var skin in skins) skin?.Dispose();
        base._ExitTree();
    }
}
