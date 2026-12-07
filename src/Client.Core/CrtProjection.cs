using System.Numerics;

namespace Crystal.Native;

// Shader按显示位置采样原画面；输入必须使用同一映射后再交给GUI和世界。
public static class CrtProjection
{
    public static Vector2 Sample(Vector2 screen, int curvature)
    {
        if (curvature <= 0 || screen.X < 0 || screen.X > 1024 || screen.Y < 0 || screen.Y > 768) return screen;
        var p = screen / new Vector2(512, 384) - Vector2.One;
        var curve = p * (Vector2.One + new Vector2(p.Y * p.Y, p.X * p.X) * (Vector2.One - p * p) * Math.Clamp(curvature, 0, 5) * .012f);
        return (curve + Vector2.One) * new Vector2(512, 384);
    }
}
