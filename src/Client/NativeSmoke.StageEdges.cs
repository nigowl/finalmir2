using Godot;
using S = ServerPackets;
using Point = System.Drawing.Point;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyStageEdges()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("mir2-spatial.", StringComparison.Ordinal))
            throw new InvalidOperationException("透视边缘检查必须使用隔离缓存。");
        stage = "透视八方向快速移动边缘覆盖";
        await Until(() => Client.HandshakeReady && Client.Assets.Ready);
        var viewport = new SubViewport { Size = new Vector2I(1024, 768), World2D = new World2D(), Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        Client.AddChild(viewport);
        var world = new WorldView { State = StageEdgeState(new(294, 576)), Assets = Client.Assets, PerspectiveStage = true, ObjectVisualHeight = true };
        viewport.AddChild(world);
        var failures = 0; var cases = 0; var black = 0;
        try
        {
            foreach (var (map, x, y, label) in new[] { ("0", 294, 576, "0-forest"), ("3", 330, 330, "3-village"),
                ("0", 304, 257, "0-city"), ("3", 630, 280, "3-city"), ("11", 230, 273, "11-city") })
            {
                var origin = new Point(x, y); world.State = StageEdgeState(origin); world.SetProcess(true);
                await world.Load(map);
                await Until(() => !world.Loading && world.PrefetchQueueCount == 0 && Client.Assets.PendingDownloads == 0);
                world.SetProcess(false);
                using var stationary = await SpatialCapture(world, viewport, label + "-edge-stationary");
                if (label is "0-city" or "3-city") await ProfileCityStage(world, viewport, label);
                foreach (var direction in Enum.GetValues<MirDirection>())
                foreach (var elapsed in new[] { 0, 250, 490 })
                {
                    world.State = StageEdgeState(origin);
                    var target = Functions.PointMove(origin, direction, 3);
                    world.State.Me!.Move(target, direction, MirAction.Running, Environment.TickCount64 - elapsed);
                    world.State.User!.Location = target;
                    world._Process(0);
                    var bounds = world.TerrainViewBounds();
                    var missing = 0;
                    foreach (var screen in new[] { new Vector2(1, 1), new Vector2(1022, 1), new Vector2(1, 766), new Vector2(1022, 766) })
                    {
                        var cell = world.CellAt(screen);
                        if (cell.X < bounds.FromX || cell.X > bounds.ToX || cell.Y < bounds.FromY || cell.Y > bounds.FloorToY) missing++;
                    }
                    using var frame = await SpatialCapture(world, viewport, elapsed == 0 ? label + "-edge-" + direction : "");
                    var background = StageEdgeBackground(frame);
                    black = Math.Max(black, background);
                    cases++;
                    if (missing != 0 || background > 24)
                    {
                        failures++;
                        GD.Print($"EDGE defect map={map} direction={direction} phase={elapsed}ms uncovered corners={missing} background samples={background}");
                    }
                }
            }
            GD.Print($"STAGE EDGE result cases={cases} failures={failures} max background samples={black}");
            if (failures != 0) throw new Exception("快速移动时透视视口越出绘制范围或暴露背景。");
            GD.Print("PASS native stage edges: eight directions, three-cell movement start/middle/end, five original forest/village/city scenes, inverse bounds and actual rendered edges.");
        }
        finally { Client.RemoveChild(viewport); viewport.QueueFree(); }
        await Client.Quit();
    }

    private async Task ProfileCityStage(WorldView world, SubViewport viewport, string label)
    {
        foreach (var height in new[] { false, true })
        {
            world.ObjectVisualHeight = height; await SettleStageRendering(world);
            var cpu = new List<double>(); var calls = new List<int>();
            for (var frame = 0; frame < 120; frame++)
            {
                world.QueueRedraw(); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                if (frame < 20) continue;
                cpu.Add(world.LastDrawMilliseconds);
                calls.Add(viewport.GetRenderInfo(Viewport.RenderInfoType.Canvas, Viewport.RenderInfo.DrawCallsInFrame));
            }
            cpu.Sort(); calls.Sort();
            GD.Print($"PROFILE city={label} height={height} actors=1 samples=100 CPU median={cpu[50]:F3}ms p95={cpu[95]:F3}ms drawCalls={calls[50]} textureBytes={Client.Assets.TextureBytes} (not GPU time)");
        }
    }

    private static GameState StageEdgeState(Point point)
    {
        var state = new GameState();
        state.Apply(new S.UserInformation { ObjectID = 0x71000000, RealId = 7, Name = "透视边缘检查", HP = 100,
            Class = MirClass.Warrior, Gender = MirGender.Male, Location = point,
            Inventory = [], Equipment = new UserItem[14], QuestInventory = [] });
        state.Me!.Armour = 1; state.Me.Hair = 0; state.Me.Weapon = -1;
        return state;
    }

    private static int StageEdgeBackground(Image image)
    {
        var background = new Color("111710"); var count = 0;
        for (var i = 4; i < 1020; i += 4)
            foreach (var y in new[] { 2, 6, 762, 766 }) if (image.GetPixel(i, y) == background) count++;
        for (var i = 8; i < 760; i += 4)
            foreach (var x in new[] { 2, 6, 1018, 1022 }) if (image.GetPixel(x, i) == background) count++;
        return count;
    }
}
