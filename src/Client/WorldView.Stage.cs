using Godot;

namespace Crystal.Native;

public partial class WorldView
{
    private bool perspectiveStageRequested, perspectiveMap;
    internal bool PerspectiveStage
    {
        get => perspectiveStageRequested && perspectiveMap;
        set => perspectiveStageRequested = value;
    }
    internal int CrtCurvature;
    internal Vector2 PointerPosition
    {
        get { var point = GetGlobalMousePosition(); var result = CrtProjection.Sample(new(point.X, point.Y), CrtCurvature); return new(result.X, result.Y); }
    }
    private Transform2D sceneTransform = Transform2D.Identity;
    private static readonly Vector2 StageFoot = new(24, 27);
    private readonly Vector2[] groundUvs = new Vector2[4];
    private static readonly Color[] GroundWhite = [Colors.White];
    private readonly Vector2[] groundCorners = new Vector2[4];
    private Vector2 StageFocus => Centre + StageFoot;

    private Vector2 ProjectGround(Vector2 point)
    {
        if (!PerspectiveStage) return point;
        var result = StageProjection.Project(new(point.X, point.Y), new(StageFocus.X, StageFocus.Y));
        return new(result.X, result.Y);
    }

    private Vector2 UnprojectGround(Vector2 point)
    {
        if (!PerspectiveStage) return point;
        var result = StageProjection.Unproject(new(point.X, point.Y), new(StageFocus.X, StageFocus.Y));
        return new(result.X, result.Y);
    }

    private Transform2D StageTransform(Vector2 position)
    {
        if (!PerspectiveStage) return Transform2D.Identity;
        if (ObjectVisualHeight && stageSurfaces.TryGetValue(CellFromPlane(position + StageFoot), out var surface))
            return RigidStageTransform(Screen(new System.Drawing.Point(surface.X, surface.Y)) + new Vector2(surface.Template.FootX, surface.Template.FootY));
        var foot = position + StageFoot;
        return RigidStageTransform(foot);
    }

    private Transform2D RigidStageTransform(Vector2 foot)
    {
        var scale = StageProjection.Scale(foot.Y, StageFocus.Y);
        return new Transform2D(new Vector2(scale, 0), new Vector2(0, scale), ProjectGround(foot) - foot * scale);
    }

    internal Vector2 GroundAnchor(System.Drawing.Point cell)
    {
        var position = Screen(cell) + new Vector2(24, 16);
        if (PerspectiveStage && ObjectVisualHeight && stageSurfaces.TryGetValue(cell, out var surface))
            return RigidStageTransform(Screen(new System.Drawing.Point(surface.X, surface.Y)) + new Vector2(surface.Template.FootX, surface.Template.FootY)) * position;
        return ProjectGround(position);
    }

    private void BeginStage(Vector2 position)
    {
        if (!PerspectiveStage) return;
        sceneTransform = StageTransform(position);
        DrawSetTransformMatrix(sceneTransform);
    }

    private void EndStage()
    {
        if (!PerspectiveStage) return;
        sceneTransform = Transform2D.Identity;
        DrawSetTransformMatrix(sceneTransform);
    }

    private void DrawSceneActor(Actor actor, long now)
    {
        BeginStage(Screen(Visual(actor, now)));
        try { DrawActor(actor, now); }
        finally { EndStage(); }
    }

    private void DrawFloor(SpriteImage image, Vector2 position)
    {
        if (PerspectiveStage) DrawStageGround(this, image.Texture, new Rect2(position, image.Size), Colors.White);
        else DrawTexture(image.Texture, position);
    }

    private void DrawStageGround(CanvasItem canvas, Texture2D texture, Rect2 rectangle, Color colour, Vector2? objectFoot = null, float height = 0)
    {
        if (!PerspectiveStage) { canvas.DrawTextureRect(texture, rectangle, false, colour); return; }
        // 未核对物件仍走连续地面；同组切片共用脚点、高度及全局条带边界。
        var colours = colour == Colors.White ? GroundWhite : [colour];
        var end = rectangle.End;
        var strip = MathF.Floor(rectangle.Position.Y / 16) * 16;
        for (; strip < end.Y; strip += 16)
        {
            var top = Math.Max(strip, rectangle.Position.Y); var bottom = Math.Min(strip + 16, end.Y);
            groundCorners[0] = objectFoot is { } foot0 ? ProjectHeight(new Vector2(rectangle.Position.X, top), foot0, height) : ProjectGround(new Vector2(rectangle.Position.X, top));
            groundCorners[1] = objectFoot is { } foot1 ? ProjectHeight(new Vector2(end.X, top), foot1, height) : ProjectGround(new Vector2(end.X, top));
            groundCorners[2] = objectFoot is { } foot2 ? ProjectHeight(new Vector2(end.X, bottom), foot2, height) : ProjectGround(new Vector2(end.X, bottom));
            groundCorners[3] = objectFoot is { } foot3 ? ProjectHeight(new Vector2(rectangle.Position.X, bottom), foot3, height) : ProjectGround(new Vector2(rectangle.Position.X, bottom));
            if (groundCorners[2].Y < 0 || groundCorners[0].Y > 768 || Math.Max(groundCorners[1].X, groundCorners[2].X) < 0 || Math.Min(groundCorners[0].X, groundCorners[3].X) > 1024) continue;
            var uvTop = (top - rectangle.Position.Y) / rectangle.Size.Y;
            var uvBottom = (bottom - rectangle.Position.Y) / rectangle.Size.Y;
            groundUvs[0] = new Vector2(0, uvTop); groundUvs[1] = new Vector2(1, uvTop);
            groundUvs[2] = new Vector2(1, uvBottom); groundUvs[3] = new Vector2(0, uvBottom);
            canvas.DrawPrimitive(groundCorners, colours, groundUvs, texture);
        }
    }

    private void QueueSceneGlow(SpriteImage image, Vector2 position, float opacity, bool ground = false) =>
        glow.Add((image, position, opacity, sceneTransform, ground));
}
