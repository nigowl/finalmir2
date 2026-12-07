using Godot;
using Crystal.Native;

public partial class Main
{
    private ColorRect crtOverlay = null!;
    private BackBufferCopy crtScreenCopy = null!;

    private void BuildScreenEffects()
    {
        var layer = new CanvasLayer { Layer = 100 }; AddChild(layer);
        // 空间感已读取过屏幕时，CRT必须重新抓取包含HUD的完整画面。
        crtScreenCopy = new BackBufferCopy { CopyMode = BackBufferCopy.CopyModeEnum.Viewport, Visible = false };
        layer.AddChild(crtScreenCopy);
        crtOverlay = new ColorRect { Name = "CrtFilter", Size = new Vector2(1024, 768), MouseFilter = MouseFilterEnum.Ignore, Visible = false,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/Crt.gdshader") } };
        layer.AddChild(crtOverlay);
    }

    internal Vector2 ScreenPoint(Vector2 position)
    {
        if (!preferences.CrtFilter || preferences.CrtCurvature == 0) return position;
        var sample = CrtProjection.Sample(new(position.X, position.Y), preferences.CrtCurvature);
        return new(sample.X, sample.Y);
    }
    private Vector2 PointerPosition => ScreenPoint(GetGlobalMousePosition());
    private bool replayingCrtInput;

    private bool RemapCrtInput(InputEvent input)
    {
        if (replayingCrtInput || input is not InputEventMouse mouse || !preferences.CrtFilter || preferences.CrtCurvature == 0) return false;
        using var mapped = (InputEventMouse)mouse.Duplicate();
        mapped.Position = ScreenPoint(mouse.Position); mapped.GlobalPosition = ScreenPoint(mouse.GlobalPosition);
        if (mapped is InputEventMouseMotion motion && mouse is InputEventMouseMotion original)
            motion.Relative = mapped.Position - ScreenPoint(mouse.Position - original.Relative);
        // 重新分发同时更新Godot的GUI悬停缓存，不能只改事件坐标而漏掉悬停/拖放。
        replayingCrtInput = true;
        try { GetViewport().PushInput(mapped, true); }
        finally { replayingCrtInput = false; }
        GetViewport().SetInputAsHandled();
        return true;
    }
}
