using System.Text.Json;
using Godot;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifySpatialEffects()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("mir2-spatial.", StringComparison.Ordinal) ||
            !WindowField<string>("settingsBaseFile").Contains("mir2-spatial.", StringComparison.Ordinal))
            throw new InvalidOperationException("空间感检查必须使用隔离缓存与设置。");
        stage = "只读原素材空间感与关闭恢复";
        await Until(() => Client.HandshakeReady && Client.Assets.Ready);
        if (OS.GetCmdlineUserArgs().Contains("--spatial-settings-only"))
        {
            await VerifySpatialSettings(new S.UserInformation { RealId = 7, Name = "空间感试验" });
            GD.Print("PASS native spatial settings: effective outdoor stage, character preference, graphics controls and CRT.");
            await Client.Quit(); return;
        }
        var viewport = new SubViewport { Size = new Vector2I(1024, 768), World2D = new World2D(), Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        Client.AddChild(viewport);
        var state = new GameState();
        var user = new S.UserInformation { ObjectID = 0x71000000, RealId = 7, Name = "空间感试验", HP = 100,
            Class = MirClass.Warrior, Gender = MirGender.Male, Location = new(294, 576),
            Inventory = [], Equipment = new UserItem[14], QuestInventory = [] };
        state.Apply(user); state.Me!.Armour = 1; state.Me.Hair = 0; state.Me.Weapon = -1;
        state.Me.CurrentHealth = state.Me.MaximumHealth = 100;
        state.Me.Colour = System.Drawing.Color.White;
        var world = new WorldView { State = state, Assets = Client.Assets, ShowHealthBars = true };
        viewport.AddChild(world);
        var hud = new ColorRect { Position = new Vector2(18, 660), Size = new Vector2(230, 68), Color = new Color("564128") };
        hud.AddChild(new Label { Text = "界面清晰度检查 · 中文 123", Position = new Vector2(8, 8) }); viewport.AddChild(hud);
        try
        {
            foreach (var (map, x, y) in new[] { ("0", 294, 576), ("3", 330, 330), ("d2011", 30, 30) })
            {
                state.Me.Location = state.User!.Location = new(x, y);
                await world.Load(map);
                await Until(() => !world.Loading && Client.Assets.PendingDownloads == 0 && world.PlayerAnimationReady(MirDirection.Down, MirAction.Standing));
                world.SetProcess(false);
                using var before = await SpatialCapture(world, viewport, map + "-before");
                world.ContactShadows = true;
                using var shadows = await SpatialCapture(world, viewport, map + "-shadows");
                if (world.ContactShadowsDrawn != 1 || before.GetData().SequenceEqual(shadows.GetData())) throw new Exception("接触阴影未绘制。");
                world.AtmosphericPerspective = true;
                world.UpdateSpatialEffects();
                using var atmosphere = await SpatialCapture(world, viewport, map + "-atmosphere");
                world.DepthOfField = true; world.UpdateSpatialEffects();
                using var after = await SpatialCapture(world, viewport, map + "-after");
                if (after.GetData().SequenceEqual(atmosphere.GetData())) throw new Exception("独立景深开关没有改变场景。");
                CheckSpatialOverlays(before, after, world);
                world.AtmosphericPerspective = false; world.UpdateSpatialEffects();
                using var dof = await SpatialCapture(world, viewport, map + "-dof");
                if (dof.GetData().SequenceEqual(shadows.GetData())) throw new Exception("景深不能脱离空气感独立开启。");
                world.ContactShadows = world.AtmosphericPerspective = world.DepthOfField = false;
                world.UpdateSpatialEffects();
                using var restored = await SpatialCapture(world, viewport, map + "-restored");
                if (!before.GetData().SequenceEqual(restored.GetData())) throw new Exception("关闭空间感未逐像素恢复。");
                if (map == "0") await VerifySpatialCrt(world, viewport);
                hud.Hide();
                using var cleanBefore = await SpatialCapture(world, viewport, map + "-preview-before");
                world.ContactShadows = world.AtmosphericPerspective = world.DepthOfField = true; world.UpdateSpatialEffects();
                using var cleanAfter = await SpatialCapture(world, viewport, map + "-preview-after");
                world.ContactShadows = world.AtmosphericPerspective = world.DepthOfField = false; world.UpdateSpatialEffects(); hud.Show();
                GD.Print($"PASS native spatial map={map}@{x},{y}: separate shadows/fog/DOF, UI and HP pixels, exact off/on/off restoration.");
                world.SetProcess(true);
            }
            await VerifyPerspectiveStage(world, viewport, hud);
            await ProfileSpatialActors(world, viewport);
            await VerifySpatialSettings(user);
        }
        finally { Client.RemoveChild(viewport); viewport.QueueFree(); }
        GD.Print("PASS native spatial effects: original maps, read-only injected actors, independent saved switches and 300-frame profiles; no server role or asset writes.");
        await Client.Quit();
    }

    private async Task<Image> SpatialCapture(WorldView world, SubViewport viewport, string suffix)
    {
        world.QueueRedraw();
        foreach (var child in world.GetChildren().OfType<CanvasItem>()) child.QueueRedraw();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = viewport.GetTexture().GetImage();
        if (suffix.Length > 0 && Argument("--screenshot") is { Length: > 0 } path) image.SavePng(Path.ChangeExtension(path, suffix + ".png"));
        return image;
    }

    private static void CheckSpatialOverlays(Image before, Image after, WorldView world)
    {
        for (var y = 665; y < 720; y++)
        for (var x = 25; x < 240; x++)
            if (before.GetPixel(x, y) != after.GetPixel(x, y)) throw new Exception("界面参与了场景后处理。");
        var bar = world.HealthBarAnchor(world.State.Me!, Environment.TickCount64);
        for (var x = (int)bar.X - 20; x < bar.X + 20; x++)
            if (before.GetPixel(x, (int)bar.Y + 2) != after.GetPixel(x, (int)bar.Y + 2)) throw new Exception("真实血条像素被虚化或染色。");
    }

    private async Task VerifySpatialCrt(WorldView world, SubViewport viewport)
    {
        var copy = new BackBufferCopy { CopyMode = BackBufferCopy.CopyModeEnum.Viewport };
        viewport.AddChild(copy);
        var crt = new ColorRect { Size = new Vector2(1024, 768),
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/Crt.gdshader") } };
        ((ShaderMaterial)crt.Material).SetShaderParameter("curvature", 0);
        viewport.AddChild(crt);
        using var before = await SpatialCapture(world, viewport, "crt-before");
        world.AtmosphericPerspective = world.DepthOfField = true; world.UpdateSpatialEffects();
        using var after = await SpatialCapture(world, viewport, "crt-after");
        for (var y = 665; y < 720; y++)
        for (var x = 25; x < 240; x++)
        {
            var difference = before.GetPixel(x, y) - after.GetPixel(x, y);
            if (Math.Abs(difference.R) + Math.Abs(difference.G) + Math.Abs(difference.B) > .06f) throw new Exception("CRT与空间感叠加丢失HUD。");
        }
        viewport.RemoveChild(crt); crt.QueueFree(); viewport.RemoveChild(copy); copy.QueueFree();
        world.AtmosphericPerspective = world.DepthOfField = false; world.UpdateSpatialEffects();
    }

    private async Task ProfileSpatialActors(WorldView world, SubViewport viewport)
    {
        stage = "250个原素材单位与300帧采样";
        world.State.Me!.Location = world.State.User!.Location = new(294, 576);
        await world.Load("0"); await Until(() => !world.Loading && Client.Assets.PendingDownloads == 0);
        for (var i = 0; i < 249; i++)
        {
            var actor = new Actor { Id = (uint)(0x72000000 + i), Kind = ObjectType.Player, Class = MirClass.Warrior, Gender = MirGender.Male,
                Armour = 1, Hair = 0, Weapon = -1, Direction = MirDirection.Down,
                Location = new(284 + i % 21, 570 + i / 21) };
            world.State.Actors[actor.Id] = actor;
        }
        world.SetProcess(false);
        foreach (var mode in new[] { "原画", "阴影", "全部", "透视舞台", "分组高度" })
        {
            world.PerspectiveStage = mode is "透视舞台" or "分组高度";
            world.ObjectVisualHeight = mode == "分组高度";
            world.ContactShadows = mode != "原画";
            world.AtmosphericPerspective = world.DepthOfField = mode is "全部" or "透视舞台" or "分组高度";
            world.UpdateSpatialEffects();
            var cpu = new List<double>(); var frames = new List<double>(); var calls = new List<int>();
            for (var i = 0; i < 320; i++)
            {
                world.QueueRedraw();
                foreach (var child in world.GetChildren().OfType<CanvasItem>()) child.QueueRedraw();
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                if (i < 20) continue;
                cpu.Add(world.LastDrawMilliseconds);
                frames.Add(Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000);
                calls.Add(viewport.GetRenderInfo(Viewport.RenderInfoType.Canvas, Viewport.RenderInfo.DrawCallsInFrame));
            }
            cpu.Sort(); frames.Sort(); calls.Sort();
            GD.Print($"PROFILE spatial 1024x768 actors=250 mode={mode} frames=300 world CPU median={cpu[150]:F3}ms p95={cpu[285]:F3}ms process median={frames[150]:F3}ms canvas draw calls={calls[150]} (not GPU time)");
        }
    }

    private async Task VerifySpatialSettings(S.UserInformation user)
    {
        stage = "真实设置开关、角色作用域与CRT组合";
        await Client.World.Load("0");
        WindowCall("CharacterSettingsPacket", user);
        var game = WindowField<Control>("game"); game.Show();
        var panel = SettingsPanel();
        var tabs = panel.GetChildren().OfType<TabContainer>().Single(); tabs.CurrentTab = 6;
        foreach (var name in new[] { "PerspectiveStage", "ObjectVisualHeight", "ContactShadows", "AtmosphericPerspective", "DepthOfField" })
        {
            var toggle = (CheckBox)panel.FindChild(name, true, false);
            if (!toggle.ButtonPressed) await ClickSelectionControl(toggle);
        }
        var path = WindowField<string>("settingsFile");
        await Until(() => File.Exists(path) && JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(path)) is
            { PerspectiveStage: true, ObjectVisualHeight: true, ContactShadows: true, AtmosphericPerspective: true, DepthOfField: true });
        CloseSettingsPanel(panel); panel = SettingsPanel();
        if (!Client.World.PerspectiveStage || !Client.World.ObjectVisualHeight || !Client.World.ContactShadows || !Client.World.AtmosphericPerspective || !Client.World.DepthOfField) throw new Exception("画面设置没有应用。");
        Setting(panel, "CRT").ButtonPressed = true; CloseSettingsPanel(panel);
        if (!WindowField<BackBufferCopy>("crtScreenCopy").Visible) throw new Exception("CRT没有启用包含HUD的屏幕复制。");
        panel = SettingsPanel();
        WindowCall("CharacterSettingsPacket", user);
        if (!Client.World.DepthOfField) throw new Exception("角色设置未重新载入。");
        WindowCall("CharacterSettingsPacket", new S.UserInformation { RealId = 8, Name = "另一角色" });
        if (Client.World.PerspectiveStage || Client.World.ObjectVisualHeight || Client.World.ContactShadows || Client.World.AtmosphericPerspective || Client.World.DepthOfField) throw new Exception("空间感设置跨角色泄漏。");
        WindowCall("OpenSettings");
        await VerifyGraphicsSettingsPage(panel);
        CloseSettingsPanel(panel); game.Hide();
    }
}
