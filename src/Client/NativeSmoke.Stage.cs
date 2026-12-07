using Godot;
using S = ServerPackets;
using Point = System.Drawing.Point;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyPerspectiveStage(WorldView world, SubViewport viewport, Control hud)
    {
        stage = "透视地面、直立精灵、鼠标反算与关闭恢复";
        var at = new Point(294, 576);
        foreach (var (map, x, y) in new[] { ("0", 294, 576), ("3", 330, 330) })
        {
            at = new Point(x, y); world.State.Me!.Location = world.State.User!.Location = at;
            world.PerspectiveStage = world.ContactShadows = world.AtmosphericPerspective = world.DepthOfField = false;
            world.SetProcess(true); await world.Load(map);
            await Until(() => !world.Loading && Client.Assets.PendingDownloads == 0);
            const uint peer = 0x73000000;
            world.State.Actors[peer] = new Actor { Id = peer, Kind = ObjectType.Player, Name = "透视人物",
                Class = MirClass.Warrior, Gender = MirGender.Male, Armour = 1, Hair = 0, Weapon = -1,
                Location = new(x + 4, y - 6), Direction = MirDirection.Down, Colour = System.Drawing.Color.White };
            world.SetProcess(false); hud.Hide();
            using var before = await SpatialCapture(world, viewport, map + "-stage-before");
            world.PerspectiveStage = true;
            using var projected = await SpatialCapture(world, viewport, map + "-stage-only");
            if (before.GetData().SequenceEqual(projected.GetData())) throw new Exception("舞台透视未改变投影。");
            VerifyStagePicking(world, at, peer);
            world.ContactShadows = world.AtmosphericPerspective = world.DepthOfField = true; world.UpdateSpatialEffects();
            using var after = await SpatialCapture(world, viewport, map + "-stage-after");
            world.PerspectiveStage = world.ContactShadows = world.AtmosphericPerspective = world.DepthOfField = false; world.UpdateSpatialEffects();
            using var restored = await SpatialCapture(world, viewport, map + "-stage-restored");
            if (!before.GetData().SequenceEqual(restored.GetData())) throw new Exception("舞台透视关闭后画面未逐像素恢复。");
            world.State.Actors.Remove(peer);
            GD.Print($"PASS native perspective map={map}@{x},{y}: perspective floor/billboards, inverse cells, actor hit target, exact restoration.");
        }
        foreach (var (map, x, y) in new[] { ("0122", 25, 18), ("0109", 10, 10), ("0126", 10, 10), ("GA10", 20, 25), ("d2011", 30, 30) })
        {
            world.State.Me!.Location = world.State.User!.Location = new(x, y);
            world.PerspectiveStage = world.ObjectVisualHeight = false; world.SetProcess(true);
            await world.Load(map); await Until(() => !world.Loading && Client.Assets.PendingDownloads == 0);
            world.SetProcess(false);
            using var plane = await SpatialCapture(world, viewport, map + "-indoor-plane");
            world.PerspectiveStage = world.ObjectVisualHeight = true;
            using var requested = await SpatialCapture(world, viewport, map + "-indoor-requested");
            if (world.PerspectiveStage || world.StageObjectsDrawn != 0 || !plane.GetData().SequenceEqual(requested.GetData()))
                throw new Exception("室内透视或物件扶正仍改变了原画：" + map);
            for (var dy = -4; dy <= 4; dy++)
            for (var dx = -4; dx <= 4; dx++)
            {
                var cell = new Point(x + dx, y + dy);
                if (world.CellAt(world.Screen(cell) + new Vector2(24, 16)) != cell) throw new Exception("室内选格没有恢复原平面。");
            }
            world.State.Me.Location = world.State.User.Location = new(294, 576); world.SetProcess(true);
            await world.Load("0"); await Until(() => !world.Loading && Client.Assets.PendingDownloads == 0);
            world.SetProcess(false);
            if (!world.PerspectiveStage) throw new Exception("出室内后没有恢复个人透视开关。");
            GD.Print($"PASS native indoor map={map}: exact original pixels/cells, no raised objects, outdoor preference restored.");
        }
        world.ObjectVisualHeight = false; hud.Show(); world.SetProcess(true);
    }

    private static Vector2 ProjectStagePixel(Vector2 point, WorldView world)
    {
        var focus = world.Centre + new Vector2(24, 27);
        var result = StageProjection.Project(new(point.X, point.Y), new(focus.X, focus.Y));
        return new(result.X, result.Y);
    }

    private static void VerifyStagePicking(WorldView world, Point at, uint peer)
    {
        for (var y = -12; y <= 8; y += 2)
        for (var x = -10; x <= 10; x += 2)
        {
            var cell = new Point(at.X + x, at.Y + y);
            var raw = world.Screen(cell) + new Vector2(24, 16);
            if (world.CellAt(ProjectStagePixel(raw, world)) != cell) throw new Exception("透视选格仍使用原平面鼠标坐标。");
        }
        var actor = world.State.Actors[peer];
        if (world.ActorAt(world.NameAnchor(actor, Environment.TickCount64), true)?.Id != peer)
            throw new Exception("透视人物点击框与实体分离。");
    }

    private async Task VerifyGraphicsSettingsPage(Control panel)
    {
        var tabs = panel.GetChildren().OfType<TabContainer>().Single(); tabs.CurrentTab = 6;
        var graphics = tabs.GetChild<Control>(6); var basic = tabs.GetChild<Control>(0);
        var crt = Setting(panel, "CRT");
        var curvature = (OptionButton)panel.FindChild("CrtCurvature", true, false);
        var strength = (OptionButton)panel.FindChild("CrtStrength", true, false);
        if (crt.GetParent() != graphics || curvature.GetParent() != graphics || strength.GetParent() != graphics ||
            basic.GetChildren().OfType<CheckBox>().Any(box => box.Text.StartsWith("CRT")))
            throw new Exception("CRT与两项参数未完整移到画面页。");
        foreach (var control in new Control[] { crt, curvature, strength, (CheckBox)panel.FindChild("PerspectiveStage", true, false), (CheckBox)panel.FindChild("ObjectVisualHeight", true, false) })
            if (control.GetRect().End.X > graphics.Size.X || control.GetRect().End.Y > graphics.Size.Y)
                throw new Exception("画面设置控件溢出原窗口。");
        await ClickSelectionControl(crt);
        if (!WindowField<ColorRect>("crtOverlay").Visible) await Until(() => WindowField<ColorRect>("crtOverlay").Visible);
        await ClickSelectionControl(curvature);
        if (!curvature.GetPopup().Visible) throw new Exception("画面页CRT弧面下拉无法点击。");
        curvature.GetPopup().Hide();
        await Screenshot("graphics-stage-crt");
        GD.Print("PASS native graphics settings: CRT/curvature/scanline all on graphics tab, original 440x350 fit and actual input.");
    }
}
