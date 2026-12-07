using Godot;

namespace Crystal.Native;

public partial class WorldView
{
    internal bool ContactShadows, AtmosphericPerspective, DepthOfField;
    internal int ContactShadowsDrawn { get; private set; }
    private ImageTexture contactShadow = null!;
    private ColorRect spatialOverlay = null!;
    private BackBufferCopy spatialScreenCopy = null!;
    private bool SpatialPostEnabled => spatialOverlay.Visible;

    private void BuildSpatialEffects()
    {
        using var image = Image.CreateEmpty(128, 64, false, Image.Format.Rgba8);
        for (var y = 0; y < 64; y++)
        for (var x = 0; x < 128; x++)
        {
            var radius = new Vector2((x - 63.5f) / 63.5f, (y - 31.5f) / 31.5f).LengthSquared();
            image.SetPixel(x, y, new Color(1, 1, 1, MathF.Pow(Math.Max(0, 1 - radius), 2)));
        }
        contactShadow = ImageTexture.CreateFromImage(image);
        spatialScreenCopy = new BackBufferCopy { CopyMode = BackBufferCopy.CopyModeEnum.Viewport, Visible = false };
        AddChild(spatialScreenCopy);
        spatialOverlay = new ColorRect { Name = "SpatialEffects", Size = new Vector2(1024, 768),
            MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/Spatial.gdshader") } };
        AddChild(spatialOverlay);
    }

    internal void UpdateSpatialEffects()
    {
        spatialOverlay.Visible = spatialScreenCopy.Visible = (AtmosphericPerspective || DepthOfField) && State.User != null && Map != null && !Loading;
        if (!SpatialPostEnabled) return;
        var material = (ShaderMaterial)spatialOverlay.Material;
        material.SetShaderParameter("atmosphere", AtmosphericPerspective);
        material.SetShaderParameter("depth_of_field", DepthOfField);
        material.SetShaderParameter("pixel_scale", renderScale);
        material.SetShaderParameter("focus", (Centre + new Vector2(24, 16)) / new Vector2(1024, 768));
    }

    private void DrawContactShadows(long now)
    {
        foreach (var (actor, _, _) in drawActors)
        {
            if (actor.Dead || actor.Hidden && actor.Id != State.User?.ObjectID ||
                actor.Kind is not (ObjectType.Player or ObjectType.Monster or ObjectType.Merchant) ||
                actor.Kind == ObjectType.Merchant && actor.Image >= 1000 || actor.Kind == ObjectType.Monster && actor.Image is >= 940 and < 1000) continue;
            var position = Screen(Visual(actor, now));
            if (position.X < -96 || position.X > 1120 || position.Y < -64 || position.Y > 832 || NameBody(actor) is not { } body) continue;
            var width = Math.Clamp(body.Size.X * .6f, 22, 64) * CompanionPetPresentation.Scale(actor);
            if (actor.RidingMount) width *= 1.15f;
            var size = new Vector2(width, width * .38f);
            // 原图已有投影，只补低透明度的脚底接触层，避免叠成黑块。
            DrawStageGround(this, contactShadow, new Rect2(position + new Vector2(24, 27) - size / 2, size),
                new Color(.10f, .13f, .18f, actor.Hidden ? .15f : .30f));
            ContactShadowsDrawn++;
        }
    }
}
