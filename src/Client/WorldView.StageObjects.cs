using Client.MirObjects;
using Godot;
using Point = System.Drawing.Point;

namespace Crystal.Native;

public partial class WorldView
{
    internal bool ObjectVisualHeight;
    private OriginalObjectGroups.Instance[] stageObjects = [];
    private readonly List<(OriginalObjectGroups.Instance Group, int Row, SpriteImage? Composite)> visibleStageObjects = new();
    private readonly HashSet<Point> stageObjectParts = new();
    private readonly Dictionary<Point, OriginalObjectGroups.Instance> stageSurfaces = new();
    private int stageObjectIndex;
    internal int StageObjectsDrawn { get; private set; }
    internal int StageObjectCount => stageObjects.Length;
    internal IEnumerable<OriginalObjectGroups.Instance> ActiveStageObjects => visibleStageObjects.Select(entry => entry.Group);

    private void PrepareStageObjects(MapViewBounds bounds)
    {
        visibleStageObjects.Clear(); stageObjectParts.Clear(); stageSurfaces.Clear(); stageObjectIndex = StageObjectsDrawn = 0;
        if (!PerspectiveStage || !ObjectVisualHeight) return;
        foreach (var group in stageObjects)
        {
            // 跨院墙的复合布局没有共同脚点；高度0保留索引，但按原连续地面绘制。
            if (group.Template.Height == 0) continue;
            if (!StageObjectVisible(group)) continue;
            var ready = true; var library = MapLibrary(group.Template.Library);
            foreach (var part in group.Template.Parts)
            {
                foreach (var variant in OriginalObjectGroups.Variants(part))
                    ready &= Assets.Sprite(library, variant.Index)?.StageBody != null;
            }
            // 整组到齐且每片原始SHA一致后才切换，不能让半棵树先升高。
            if (!ready) continue;
            var composite = group.Template.Rigid ? Assets.StageObject(group.Template, StageDoorMask(group)) : null;
            if (group.Template.Rigid && composite == null) continue;
            var row = (int)MathF.Floor(group.Y + group.Template.FootY / 32);
            visibleStageObjects.Add((group, Math.Clamp(row, bounds.FromY, bounds.ObjectToY), composite));
            foreach (var part in group.Template.Parts)
            {
                var cell = new Point(group.X + part.X, group.Y + part.Y); stageObjectParts.Add(cell);
                if (composite != null && StagePartFloor(part) && Walkable(cell)) stageSurfaces[cell] = group;
            }
        }
        visibleStageObjects.Sort((left, right) => left.Row != right.Row ? left.Row.CompareTo(right.Row) : left.Group.X.CompareTo(right.Group.X));
    }

    private bool StageObjectVisible(OriginalObjectGroups.Instance group)
    {
        var template = group.Template;
        var origin = Screen(new Point(group.X, group.Y)); var foot = origin + new Vector2(group.Template.FootX, group.Template.FootY);
        var a = ProjectObject(origin + new Vector2(template.Left, template.Top), foot, template);
        var b = ProjectObject(origin + new Vector2(template.Right, template.Top), foot, template);
        var c = ProjectObject(origin + new Vector2(template.Left, template.Bottom), foot, template);
        var d = ProjectObject(origin + new Vector2(template.Right, template.Bottom), foot, template);
        return Math.Min(a.X, c.X) < 1024 && Math.Max(b.X, d.X) > 0 && a.Y < 768 && c.Y > 0;
    }

    private int StageDoorMask(OriginalObjectGroups.Instance group)
    {
        var mask = 0;
        foreach (var part in group.Template.Parts)
            if (part.DoorOffset != 0 && State.OpenDoors.Contains(Map!.MapCells[group.X + part.X, group.Y + part.Y].DoorIndex)) mask |= 1 << part.DoorGroup;
        return mask;
    }

    private void DrawStageObjectGround()
    {
        for (var pass = 0; pass < 2; pass++)
        foreach (var (group, _, composite) in visibleStageObjects)
        {
            var origin = Screen(new Point(group.X, group.Y));
            if (composite != null)
            {
                if (pass == 0)
                {
                    DrawStageObjectPart(this, composite.StageGround!, new Rect2(composite.Offset, composite.Size), origin, group.Template);
                }
                continue;
            }
            foreach (var part in group.Template.Parts)
            {
                if (StagePartFloor(part) != (pass == 0)) continue;
                var sprite = TerrainSprite(Map!.MapCells[group.X + part.X, group.Y + part.Y], true, frameTime, out _)!;
                var position = origin + new Vector2(part.X * 48, part.Y * 32);
                if (StagePartFloor(part)) DrawFloor(sprite, position);
                else DrawStageGround(this, sprite.StageGround!, new Rect2(position + new Vector2(0, 32 - sprite.Size.Y), sprite.Size), Colors.White);
            }
        }
    }

    private void DrawStageObjectsAtRow(int row)
    {
        while (stageObjectIndex < visibleStageObjects.Count && visibleStageObjects[stageObjectIndex].Row <= row)
        {
            var entry = visibleStageObjects[stageObjectIndex++]; var group = entry.Group;
            var origin = Screen(new Point(group.X, group.Y));
            if (entry.Composite is { } composite)
            {
                DrawStageObjectPart(this, composite.StageBody!, new Rect2(composite.Offset, composite.Size), origin, group.Template);
                DrawStageObjectAnimations(group, origin);
                StageObjectsDrawn++; continue;
            }
            foreach (var part in group.Template.Parts)
            {
                var sprite = TerrainSprite(Map!.MapCells[group.X + part.X, group.Y + part.Y], true, frameTime, out _)!;
                if (StagePartFloor(part)) continue;
                var position = new Vector2(part.X * 48, (part.Y + 1) * 32 - sprite.Size.Y);
                DrawStageObjectPart(this, sprite.StageBody!, new Rect2(position, sprite.Size), origin, group.Template);
            }
            StageObjectsDrawn++;
        }
    }

    private void DrawStageObjectAnimations(OriginalObjectGroups.Instance group, Vector2 origin)
    {
        foreach (var part in group.Template.Parts)
        {
            if (part.Animation == 0) continue;
            var cell = Map!.MapCells[group.X + part.X, group.Y + part.Y];
            var image = TerrainSprite(cell, true, frameTime, out var floor)!;
            var position = new Vector2(part.X * 48, part.Y * 32 + (floor ? 0 : 32 - image.Size.Y));
            if ((part.Animation & 0x80) == 0)
                DrawStageObjectPart(this, image.Texture, new Rect2(position, image.Size), origin, group.Template);
            else
            {
                // 原加法光晕保留逐帧播放，但必须和灯架共用脚点，不能留在地面曲线上。
                var foot = origin + new Vector2(group.Template.FootX, group.Template.FootY);
                var scale = StageProjection.Scale(foot.Y, StageFocus.Y);
                sceneTransform = new Transform2D(new Vector2(scale, 0), new Vector2(0, scale), ProjectGround(foot) - foot * scale);
                // 加法地图帧的原偏移锚定灯头，不能只按图片底边摆放光晕。
                QueueSceneGlow(image, origin + position + image.Offset, 1);
                sceneTransform = Transform2D.Identity;
            }
        }
    }

    private void DrawStageObjectPart(CanvasItem canvas, Texture2D texture, Rect2 rectangle, Vector2 origin, OriginalObjectGroups.Template template)
    {
        var localFoot = new Vector2(template.FootX, template.FootY); var foot = origin + localFoot;
        if (!template.Rigid) { DrawStageGround(canvas, texture, new Rect2(origin + rectangle.Position, rectangle.Size), Colors.White, foot, template.Height); return; }
        // 在同一个局部整数坐标系缩放，避免各片分别缩放和抵消大坐标后产生采样裂缝。
        var scale = StageProjection.Scale(foot.Y, StageFocus.Y);
        canvas.DrawSetTransformMatrix(new Transform2D(new Vector2(scale, 0), new Vector2(0, scale), ProjectGround(foot) - localFoot * scale));
        canvas.DrawTextureRect(texture, rectangle, false);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);
    }

    private Vector2 ProjectObject(Vector2 point, Vector2 foot, OriginalObjectGroups.Template template)
    {
        if (!template.Rigid) return ProjectHeight(point, foot, template.Height);
        var result = StageProjection.ProjectRigid(new(point.X, point.Y), new(foot.X, foot.Y), new(StageFocus.X, StageFocus.Y));
        return new(result.X, result.Y);
    }

    private static bool StagePartFloor(OriginalObjectGroups.Part part) => (part.Width, part.Height) is (48, 32) or (96, 64);

    private Vector2 ProjectHeight(Vector2 point, Vector2 foot, float height)
    {
        var result = StageProjection.ProjectElevated(new(point.X, point.Y), new(foot.X, foot.Y), height, new(StageFocus.X, StageFocus.Y));
        return new(result.X, result.Y);
    }
}
