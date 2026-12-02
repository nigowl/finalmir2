using Crystal.Native;
using Godot;

public partial class OriginalArt
{
    public static Texture2D InterfaceTexture(string library, int index, SpriteImage image) => (library, index) switch
    {
        ("Title", 504) => CharacterPanelSkin(image),
        ("Prguse", 65) => SelectionSkin(image),
        ("Title", 196) or ("Prguse", 180) => DialogSkin(image),
        ("Prguse", 961) => QuestJournalSkin(image),
        ("Prguse", 950) or ("Prguse", 960) => WindowBackground(image),
        ("Title", >= 658 and <= 663) => CharacterRowSkin(image),
        _ => image.Texture
    };

    public static Texture2D SelectionSkin(SpriteImage image)
    {
        using var source = image.Texture.GetImage();
        using var row = source.GetRegion(new Rect2I(636, 193, 288, 54));
        // 原底图烘焙了四个空框，先清除再按五个真实选角位置接续。
        source.FillRect(new Rect2I(634, 190, 294, 374), source.GetPixel(630, 260));
        for (var i = 0; i < Globals.MaxCharacterCount; i++)
            source.BlitRect(row, new Rect2I(0, 0, row.GetWidth(), row.GetHeight()), new Vector2I(637, 194 + 78 * i));
        return ImageTexture.CreateFromImage(source);
    }

    public static Texture2D DialogSkin(SpriteImage image)
    {
        using var source = ReadWindowBackground(image);
        using var corner = source.GetRegion(new Rect2I(0, 0, 32, 33));
        // 原 NPC 底图已经画了关闭图标，通用框须换成花角，关闭图标由控件负责。
        corner.FlipX(); source.BlitRect(corner, new Rect2I(0, 4, 28, 29), new Vector2I(source.GetWidth() - 32, 4));
        return ImageTexture.CreateFromImage(source);
    }

    private static Texture2D WindowBackground(SpriteImage image)
    {
        using var source = ReadWindowBackground(image);
        return ImageTexture.CreateFromImage(source);
    }

    private static Image ReadWindowBackground(SpriteImage image)
    {
        using var original = image.Texture.GetImage();
        using var cropped = original.GetRegion(original.GetUsedRect());
        cropped.Convert(Image.Format.Rgba8);
        var width = cropped.GetWidth(); var height = cropped.GetHeight(); var pixels = cropped.GetData();
        var repaired = (byte[])pixels.Clone();
        // 窗口补齐直角和透明漏缝，只取原像素，避免逐点传播金边或添加黑色角垫。
        for (var index = 0; index < width * height; index++)
        {
            if (pixels[index * 4 + 3] != 0) continue;
            var x = index % width; var y = index / width;
            var edge = Math.Clamp(y, Math.Min(4, height / 2), Math.Max(height / 2, height - 5)) * width + x;
            if (pixels[edge * 4 + 3] != 0) { Array.Copy(pixels, edge * 4, repaired, index * 4, 4); continue; }
            for (var distance = 1; distance < width; distance++)
            {
                var neighbour = x + distance < width && pixels[(index + distance) * 4 + 3] != 0 ? index + distance :
                    x >= distance && pixels[(index - distance) * 4 + 3] != 0 ? index - distance : -1;
                if (neighbour < 0) continue;
                Array.Copy(pixels, neighbour * 4, repaired, index * 4, 4); break;
            }
        }
        // 原图还烘焙了斜切暗边，整圈外侧4px按横/竖直边重接，避免只补角仍有折线。
        var edgePixels = (byte[])repaired.Clone();
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var horizontal = Math.Min(x, width - 1 - x); var vertical = Math.Min(y, height - 1 - y);
            if (horizontal >= 4 && vertical >= 4) continue;
            var edge = horizontal < vertical ? (height / 2 * width + x) * 4 : (y * width + width / 2) * 4;
            Array.Copy(edgePixels, edge, repaired, (y * width + x) * 4, 4);
        }
        return Image.CreateFromData(width, height, false, Image.Format.Rgba8, repaired);
    }

    public static Texture2D InventorySkin(SpriteImage image)
    {
        using var frame = DialogSkin(image);
        using var source = frame.GetImage();
        using var skin = Image.CreateEmpty(source.GetWidth(), source.GetHeight() + ClientUi.InventoryExtraHeight, false, Image.Format.Rgba8);
        skin.BlitRect(source, new Rect2I(0, 0, source.GetWidth(), 37), Vector2I.Zero);
        // 逐行复用原格子和两侧边框，不拉伸格子，也不保留底图的特殊空位。
        for (var row = 0; row < ClientUi.InventoryRows; row++)
            skin.BlitRect(source, new Rect2I(0, 70, source.GetWidth(), 33), new Vector2I(0, 37 + row * 33));
        // 格线只由服务端实际容量绘制，不能让旧服46格看起来也开放了80格。
        skin.FillRect(new Rect2I(9, 37, 295, ClientUi.InventoryRows * 33), source.GetPixel(12, 75));
        skin.BlitRect(source, new Rect2I(0, 202, source.GetWidth(), source.GetHeight() - 202), new Vector2I(0, 202 + ClientUi.InventoryExtraHeight));
        return ImageTexture.CreateFromImage(skin);
    }

    public static Texture2D MaterialInventorySkin(SpriteImage image)
    {
        using var frame = DialogSkin(image);
        using var source = frame.GetImage();
        using var row = source.GetRegion(new Rect2I(0, 70, source.GetWidth(), 33));
        for (var index = 0; index < 5; index++)
            source.BlitRect(row, new Rect2I(0, 0, row.GetWidth(), 33), new Vector2I(0, 37 + index * 33));
        // 只用原底纹盖掉金币/负重图标和信息底板，保留完整高度、底边及两角。
        for (var x = 20; x < 293; x += 248)
            source.BlitRect(source, new Rect2I(32, 10, Math.Min(248, 293 - x), 20), new Vector2I(x, 211));
        return ImageTexture.CreateFromImage(source);
    }

    public static Texture2D ButtonSkin(SpriteImage image)
    {
        using var source = image.Texture.GetImage();
        using var skin = Image.CreateEmpty(24, source.GetHeight(), false, Image.Format.Rgba8);
        // 去掉烘焙的“关闭”文字，只保留同一按钮的完整边饰与棕色底。
        skin.BlitRect(source, new Rect2I(0, 0, 12, source.GetHeight()), Vector2I.Zero);
        skin.BlitRect(source, new Rect2I(source.GetWidth() - 12, 0, 12, source.GetHeight()), new Vector2I(12, 0));
        return ImageTexture.CreateFromImage(skin);
    }

    public static Texture2D TabSkin(SpriteImage selected, bool inactive = false)
    {
        using var source = selected.Texture.GetImage();
        using var tab = source.GetRegion(source.GetUsedRect());
        using var skin = Image.CreateEmpty(17, tab.GetHeight(), false, Image.Format.Rgba8);
        // 原角色页签两侧各8像素没有文字，拼成可伸展底图，完整保留圆角、金边和纵向高光。
        skin.BlitRect(tab, new Rect2I(0, 0, 8, tab.GetHeight()), Vector2I.Zero);
        skin.BlitRect(tab, new Rect2I(8, 0, 1, tab.GetHeight()), new Vector2I(8, 0));
        skin.BlitRect(tab, new Rect2I(tab.GetWidth() - 8, 0, 8, tab.GetHeight()), new Vector2I(9, 0));
        if (inactive)
        {
            // 普通态只降低亮度，不另铺底色破坏边线；四个页签共用完整轮廓。
            for (var y = 0; y < skin.GetHeight(); y++)
            for (var x = 0; x < skin.GetWidth(); x++)
            {
                var pixel = skin.GetPixel(x, y);
                if (pixel.A == 0) continue;
                skin.SetPixel(x, y, pixel.Darkened(.35f));
            }
        }
        return ImageTexture.CreateFromImage(skin);
    }

    private static Texture2D QuestJournalSkin(SpriteImage image)
    {
        using var source = ReadWindowBackground(image);
        // 滚动交由 ScrollContainer；用内容边缘填掉底图上不可操作的滚动槽和箭头。
        for (var x = 291; x < 307; x++)
            source.BlitRect(source, new Rect2I(290, 32, 1, 399), new Vector2I(x, 32));
        return ImageTexture.CreateFromImage(source);
    }

    public static Texture2D CharacterPanelSkin(SpriteImage image)
    {
        using var source = ReadWindowBackground(image);
        // 用正文区域的完整横截面接续边框，不能只填中间而切断两侧边线并留下旧页签折角。
        for (var y = 68; y < 100; y++)
            source.BlitRect(source, new Rect2I(0, 100, source.GetWidth(), 1), new Vector2I(0, y));
        return ImageTexture.CreateFromImage(source);
    }

    public static Texture2D CharacterRowSkin(SpriteImage image)
    {
        using var source = image.Texture.GetImage();
        // 标签区与空白处共用同一纵向底色，仅复制无字列，不触碰职业图标、边框和值字段。
        foreach (var area in new[] { new Rect2I(74, 5, 34, 19), new Rect2I(74, 26, 34, 20), new Rect2I(143, 26, 34, 20) })
        for (var x = area.Position.X; x < area.End.X; x++)
            source.BlitRect(source, new Rect2I(65, area.Position.Y, 1, area.Size.Y), new Vector2I(x, area.Position.Y));
        return ImageTexture.CreateFromImage(source);
    }

    public static Texture2D SimpleFrameSkin(SpriteImage image, float opacity, bool square)
    {
        using var source = ReadWindowBackground(image);
        using var skin = Image.CreateEmpty(24, 24, false, Image.Format.Rgba8);
        var background = new Color("17130f") with { A = opacity };
        // 只复用背包外沿四像素的明暗金边，阴影限于框外，避免重复合成压暗半透明正文。
        for (var y = 0; y < 24; y++)
        for (var x = 0; x < 24; x++)
        {
            var distance = Edge(x + .5f, y + .5f);
            var inset = (int)-distance;
            var colour = distance < 0 ? inset < 4 ? source.GetPixel(inset, 70) : background :
                new Color(0, 0, 0, .14f * Math.Clamp(1 - Math.Max(Edge(x + .5f, y - .5f), 0) / 3, 0, 1));
            skin.SetPixel(x, y, colour);
        }
        return ImageTexture.CreateFromImage(skin);

        float Edge(float x, float y)
        {
            if (square) return Math.Max(Math.Abs(x - 12), Math.Abs(y - 12)) - 9;
            var corner = new Vector2(Math.Abs(x - 12) - 5, Math.Abs(y - 12) - 5);
            return new Vector2(Math.Max(corner.X, 0), Math.Max(corner.Y, 0)).Length() + Math.Min(Math.Max(corner.X, corner.Y), 0) - 4;
        }
    }

    public static Texture2D FrameSkin(SpriteImage image, bool transparent = false)
    {
        using var source = ReadWindowBackground(image);
        using var skin = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
        skin.Fill(transparent ? Colors.Transparent : source.GetPixel(source.GetWidth() / 2, 70));
        // 四角各保留完整 24 像素花纹，直边独立延展，不能只裁最外面几条线。
        foreach (var x in new[] { 0, 40 })
        foreach (var y in new[] { 0, 40 })
        {
            using var corner = source.GetRegion(new Rect2I(x == 0 || y == 0 ? 0 : source.GetWidth() - 24, y == 0 ? 0 : source.GetHeight() - 24, 24, 24));
            if (x == 40 && y == 0) corner.FlipX();
            if (transparent) RemoveCornerMatte(corner, x != 0, y != 0);
            skin.BlendRect(corner, new Rect2I(0, 0, 24, 24), new Vector2I(x, y));
        }
        for (var offset = 24; offset < 40; offset++)
        {
            skin.BlitRect(source, new Rect2I(source.GetWidth() / 2, 0, 1, 4), new Vector2I(offset, 0));
            skin.BlitRect(source, new Rect2I(source.GetWidth() / 2, source.GetHeight() - 4, 1, 4), new Vector2I(offset, 60));
            skin.BlitRect(source, new Rect2I(0, 70, 4, 1), new Vector2I(0, offset));
            skin.BlitRect(source, new Rect2I(source.GetWidth() - 4, 70, 4, 1), new Vector2I(60, offset));
        }
        return ImageTexture.CreateFromImage(skin);
    }

    private static void RemoveCornerMatte(Image corner, bool right, bool bottom)
    {
        // 角饰只保留金色部分，其余由对应地图或面板底色填充，避免暗点或异色方块。
        for (var y = 0; y < 24; y++)
        for (var x = 0; x < 24; x++)
        {
            var colour = corner.GetPixel(x, y);
            var edgeX = right ? 23 - x : x; var edgeY = bottom ? 23 - y : y;
            if (colour.R + colour.G + colour.B < .9f || edgeX >= 4 && edgeY >= 4 && edgeX + edgeY > 30)
                corner.SetPixel(x, y, Colors.Transparent);
        }
    }
}
