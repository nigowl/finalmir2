using System.Numerics;

namespace Crystal.Native;

// 只转换显示坐标；网络、寻路与资产格位仍使用原地图坐标。
public static class StageProjection
{
    private static readonly HashSet<string> OutdoorMaps = new(StringComparer.OrdinalIgnoreCase)
    {
        "0", "1", "2", "3", "4", "5", "6", "11", "UMM", "MORAE", "WhiteVillage", "11yearvilliage",
        "GA0", "GA1", "GA2", "GA3", "GA4", "GA5", "GA6", "GA7", "GA8", "GA9",
        "hyunwol3", "DogYoHyun", "DogYoArena2", "NAMMAN2", "HELL00", "r001"
    };

    // 原协议没有室内标记；只放行已核对的室外原图，新增或未知地图先保留原画。
    public static bool AllowsMap(string file) => OutdoorMaps.Contains(Path.GetFileNameWithoutExtension(file.Replace('\\', '/')));

    public const float Distance = 1400;
    private const float MinimumScale = .36787945f, MaximumScale = 2.7182817f;

    public static float Scale(float y, float focusY) => MathF.Exp(Math.Clamp((y - focusY) / Distance, -1, 1));

    public static Vector2 Project(Vector2 point, Vector2 focus)
    {
        var depth = (point.Y - focus.Y) / Distance;
        var bounded = Math.Clamp(depth, -1, 1);
        var scale = MathF.Exp(bounded);
        // 纵向使用缩放的积分，局部高宽同比例，避免远处树冠/建筑被额外压扁。
        return focus + new Vector2((point.X - focus.X) * scale, Distance * (scale - 1 + (depth - bounded) * scale));
    }

    public static Vector2 ProjectRigid(Vector2 point, Vector2 foot, Vector2 focus) =>
        Project(foot, focus) + (point - foot) * Scale(foot.Y, focus.Y);

    public static Vector2 ProjectElevated(Vector2 point, Vector2 foot, float height, Vector2 focus)
    {
        var elevation = Math.Clamp(foot.Y - point.Y, 0, Math.Max(0, height));
        var ground = point + new Vector2(0, elevation);
        return Project(ground, focus) - new Vector2(0, elevation * Scale(ground.Y, focus.Y));
    }

    public static Vector2 Unproject(Vector2 point, Vector2 focus)
    {
        var depth = (point.Y - focus.Y) / Distance;
        var scale = Math.Clamp(1 + depth, MinimumScale, MaximumScale);
        var original = depth < MinimumScale - 1 ? -1 + (depth - MinimumScale + 1) / MinimumScale
            : depth > MaximumScale - 1 ? 1 + (depth - MaximumScale + 1) / MaximumScale : MathF.Log(scale);
        return focus + new Vector2((point.X - focus.X) / scale, original * Distance);
    }
}
