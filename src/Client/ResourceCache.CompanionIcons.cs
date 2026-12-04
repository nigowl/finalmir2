using Godot;

namespace Crystal.Native;

public sealed partial class ResourceCache
{
    public Texture2D? PetIcon(IntelligentCreatureType type)
    {
        var image = PetCompanions.PetImage(PetCompanions.Family(type));
        var library = image >= 10000 ? $"Pet/{image - 10000:00}" : $"Monster/{image:000}";
        if (Frames(library)?.Frames.GetValueOrDefault(MirAction.Standing) is not { } frame) return null;
        return Sprite(library, frame.Start + (int)MirDirection.DownLeft * frame.OffSet)?.IconTexture;
    }

    public Texture2D? ItemIcon(ItemInfo info)
    {
        if (info.Type == ItemType.Pets && PetCompanions.IsPet((IntelligentCreatureType)info.Shape)) return PetIcon((IntelligentCreatureType)info.Shape);
        // 统一斜侧视角并裁掉透明边，避免大画布和正面细长造型缩成一点。
        if (PetCompanions.MountLevel(info) > 0) return Sprite($"Mount/{info.Shape:00}", (int)MirDirection.DownLeft * 4)?.IconTexture;
        return Sprite("Items", info.Image)?.Texture;
    }
}
