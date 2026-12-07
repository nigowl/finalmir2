using Client.MirObjects;
using Godot;

namespace Crystal.Native;

public sealed partial class ResourceCache
{
    internal SpriteImage? StageObject(OriginalObjectGroups.Template template, int openDoors)
    {
        var key = (Library: "@stage/" + template.Name, Index: openDoors);
        if (CachedSprite(key.Library, key.Index) is { } cached) return cached;
        if (decodeTicks >= System.Diagnostics.Stopwatch.Frequency / 250) return null;
        var sprites = new List<(OriginalObjectGroups.Part Part, SpriteImage Sprite)>();
        foreach (var part in template.Parts)
        {
            if (part.Animation != 0) continue;
            var index = part.Index + (part.DoorOffset != 0 && (openDoors & (1 << part.DoorGroup)) != 0 ? part.DoorOffset : 0);
            var sprite = CachedSprite(MapTileLibraries.Resolve(template.Library), index);
            if (sprite?.StageBody == null) return null;
            sprites.Add((part, sprite));
        }
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var size = new Vector2I(template.Right - template.Left, template.Bottom - template.Top);
        using var body = Image.CreateEmpty(size.X, size.Y, false, Image.Format.Rgba8);
        using var ground = Image.CreateEmpty(size.X, size.Y, false, Image.Format.Rgba8);
        // 原基座、投影和实体完整保留，三层共用同一脚点和刚性缩放。
        for (var pass = 0; pass < 3; pass++)
        foreach (var (part, sprite) in sprites)
        {
            var floor = (part.Width, part.Height) is (48, 32) or (96, 64);
            if (floor != (pass == 0)) continue;
            using var pixels = (floor ? sprite.Texture : pass == 1 ? sprite.StageGround! : sprite.StageBody!).GetImage();
            var position = new Vector2I(part.X * 48 - template.Left, part.Y * 32 + (floor ? 0 : 32 - (int)sprite.Size.Y) - template.Top);
            (pass == 2 ? body : ground).BlendRect(pixels, new Rect2I(Vector2I.Zero, pixels.GetSize()), position);
        }
        var upright = ImageTexture.CreateFromImage(body); var shadow = ImageTexture.CreateFromImage(ground);
        var image = new SpriteImage(upright, new(template.Left, template.Top), new(size.X, size.Y)) { StageBody = upright, StageGround = shadow };
        CacheTexture(key, image); decodeTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        return image;
    }
}
