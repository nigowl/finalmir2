using System.Numerics;
using Crystal.Native;

internal static class StageProjectionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        Crt(check);
        foreach (var file in new[] { "0", "4.map", "Maps/WhiteVillage.map", @"Maps\GA9.map", "dogyoHYUN" })
            check(StageProjection.AllowsMap(file), "已核对室外地图被错误禁用透视：" + file);
        foreach (var file in new[] { "0122", "0109.map", "0126", "DY_Craft1", "GA10", "d2011", "custom-house", "", "Unknown/4-room.map" })
            check(!StageProjection.AllowsMap(file), "室内或未知地图被错误启用透视：" + file);
        var focus = new Vector2(504, 379);
        check(StageProjection.Project(focus, focus) == focus && StageProjection.Scale(focus.Y, focus.Y) == 1,
            "透视舞台移动了本人脚点或改变本人大小");
        check(StageProjection.Scale(0, focus.Y) < 1 && StageProjection.Scale(600, focus.Y) > 1,
            "舞台透视未近大远小");
        for (var y = 0; y <= 768; y += 32)
        for (var x = 0; x <= 1024; x += 48)
        {
            var screen = new Vector2(x, y);
            var world = StageProjection.Unproject(screen, focus);
            check(Vector2.Distance(StageProjection.Project(world, focus), screen) < .001f,
                "屏幕选格反投影有误或边缘不稳定");
        }
        var previous = float.NegativeInfinity;
        for (var y = -600; y <= 900; y += 16)
        {
            var projected = StageProjection.Project(new Vector2(600, y), focus);
            check(float.IsFinite(projected.X) && float.IsFinite(projected.Y) && projected.Y > previous,
                "舞台透视不单调，可能颠倒前后遮挡");
            previous = projected.Y;
        }
        foreach (var y in new[] { -10000f, -4000, -1400, -600, -400, 0, 400, 1400, 4000, 10000 })
        {
            var point = focus + new Vector2(300, y);
            var projected = StageProjection.Project(point, focus);
            check(float.IsFinite(projected.X) && float.IsFinite(projected.Y) &&
                Vector2.Distance(StageProjection.Unproject(projected, focus), point) < .01f,
                "屏外建筑坐标发生投影奇点或逆变换不一致");
        }
        foreach (var y in new[] { -600f, -400, -200, 0, 200, 400 })
        {
            var point = focus + new Vector2(0, y);
            var origin = StageProjection.Project(point, focus);
            var horizontal = StageProjection.Project(point + Vector2.UnitX, focus).X - origin.X;
            var vertical = StageProjection.Project(point + Vector2.UnitY, focus).Y - origin.Y;
            check(Math.Abs(vertical / horizontal - 1) < .005f, "远端地图纵向被额外压扁，局部高宽比例改变");
        }
    }

    private static void Crt(Action<bool, string> check)
    {
        check(CrtProjection.Sample(new(96, 112), 0) == new Vector2(96, 112) && CrtProjection.Sample(new(-20, 112), 5) == new Vector2(-20, 112),
            "平面CRT或窗口留边错误改写鼠标位置");
        for (var curve = 0; curve <= 5; curve++)
        {
            for (var y = 0; y <= 768; y += 32)
            for (var x = 0; x <= 1024; x += 32)
            {
                var point = new Vector2(x, y); var sample = CrtProjection.Sample(point, curve);
                check(float.IsFinite(sample.X) && float.IsFinite(sample.Y) && sample.X >= 0 && sample.X <= 1024 && sample.Y >= 0 && sample.Y <= 768,
                    "CRT弧面采样超出画面生成黑边");
                var display = sample;
                for (var iteration = 0; iteration < 20; iteration++) display += point - CrtProjection.Sample(display, curve);
                check(Vector2.Distance(CrtProjection.Sample(display, curve), point) < .001f, "CRT显示位置与输入反算不一致");
            }
            foreach (var edge in new[] { Vector2.Zero, new Vector2(1024, 0), new Vector2(0, 768), new Vector2(1024, 768), new Vector2(512, 384) })
                check(CrtProjection.Sample(edge, curve) == edge, "CRT移动四角或画面中心");
        }
    }

}
