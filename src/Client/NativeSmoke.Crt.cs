using Godot;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyCrtCompleteness()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("mir2-spatial.", StringComparison.Ordinal))
            throw new InvalidOperationException("CRT检查必须使用隔离缓存。");
        await Until(() => Client.HandshakeReady && Client.Assets.Ready);
        stage = "CRT全部档位、逻辑/物理像素及弧面点击";
        var viewport = new SubViewport { Size = new(1024, 768), World2D = new World2D(), Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        Client.AddChild(viewport);
        var sample = new ColorRect { Size = new(2048, 1536), Color = new Color(.65f, .65f, .65f) }; viewport.AddChild(sample);
        var copy = new BackBufferCopy { CopyMode = BackBufferCopy.CopyModeEnum.Viewport }; viewport.AddChild(copy);
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/Crt.gdshader") };
        var crt = new ColorRect { Size = sample.Size, Material = material }; viewport.AddChild(crt);
        var failures = new List<string>();
        try
        {
            foreach (var size in new[] { new Vector2I(1024, 768), new Vector2I(1280, 960), new Vector2I(2048, 1536) })
            {
                viewport.Size = size; sample.Size = crt.Size = size; material.SetShaderParameter("curvature", 0);
                var contrasts = new List<float>();
                for (var level = 1; level <= 5; level++)
                {
                    material.SetShaderParameter("strength", level);
                    using var frame = await CrtFrame(viewport); var (contrast, channels) = CrtContrast(frame);
                    contrasts.Add(contrast);
                    if (contrast < .035f || channels != 3) failures.Add($"{size} CRT{level}: contrast={contrast:F4}, RGB={channels}");
                }
                if (contrasts.Zip(contrasts.Skip(1)).Any(pair => pair.Second <= pair.First + .002f)) failures.Add($"{size}扫描线并非逐档增强");
                for (var curve = 0; curve <= 5; curve++)
                {
                    material.SetShaderParameter("curvature", curve);
                    using var frame = await CrtFrame(viewport);
                    foreach (var point in new[] { new Vector2I(1, 1), new Vector2I(size.X - 2, 1), new Vector2I(1, size.Y - 2), size - new Vector2I(2, 2) })
                        if (frame.GetPixelv(point).R < .03f) failures.Add($"{size}弧面{curve}缺角或黑边");
                }
                GD.Print($"CRT MATRIX size={size} levels1..5={string.Join('/', contrasts.Select(value => value.ToString("F4")))}");
            }
            await VerifyCrtLocalUv(viewport, sample, crt, material, failures);
            sample.Color = Colors.Black;
            using (var black = await CrtFrame(viewport))
                if (black.GetPixelv(black.GetSize() / 2) != Colors.Black) failures.Add("CRT抬高纯黑");
            crt.Hide(); sample.Color = new Color(.31f, .44f, .58f);
            using var off = await CrtFrame(viewport); crt.Show(); using var on = await CrtFrame(viewport); crt.Hide(); using var restored = await CrtFrame(viewport);
            if (!off.GetData().SequenceEqual(restored.GetData()) || off.GetData().SequenceEqual(on.GetData())) failures.Add("CRT开关未精确恢复或未生效");
            await VerifyCrtPointer(failures);
        }
        finally { Client.RemoveChild(viewport); viewport.QueueFree(); }
        foreach (var failure in failures) GD.Print("CRT defect: " + failure);
        if (failures.Count > 0) throw new Exception($"CRT完整性检查发现{failures.Count}项问题。");
        GD.Print("PASS native CRT completeness: three physical sizes, five scanline/six curvature levels, RGB mask, corners, black, exact restoration and real curved GUI pointer.");
        await Client.Quit();
    }

    private async Task VerifyCrtLocalUv(SubViewport viewport, ColorRect sample, ColorRect crt, ShaderMaterial material, List<string> failures)
    {
        viewport.Size = new(1024, 768); sample.Size = crt.Size = viewport.Size;
        material.SetShaderParameter("curvature", 5); material.SetShaderParameter("strength", 3);
        using var full = await CrtFrame(viewport);
        viewport.Size = new(1430, 1000); sample.Size = viewport.Size; crt.Position = new(201, 66);
        using var inset = await CrtFrame(viewport);
        foreach (var point in new[] { new Vector2I(1, 1), new Vector2I(512, 384), new Vector2I(1022, 766), new Vector2I(160, 190) })
        {
            var delta = full.GetPixelv(point) - inset.GetPixelv(point + new Vector2I(201, 66));
            if (Math.Abs(delta.R) + Math.Abs(delta.G) + Math.Abs(delta.B) > .02f) failures.Add("留边窗口改变CRT逻辑UV：" + point);
        }
        var outside = inset.GetPixel(100, 100) - sample.Color;
        if (Math.Abs(outside.R) + Math.Abs(outside.G) + Math.Abs(outside.B) > .01f) failures.Add("CRT污染画面外留边");
        crt.Position = Vector2.Zero; crt.Size = viewport.Size;
    }

    private async Task<Image> CrtFrame(SubViewport viewport)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return viewport.GetTexture().GetImage();
    }

    private static (float Contrast, int Channels) CrtContrast(Image frame)
    {
        var centre = frame.GetSize() / 2; var rows = new List<float>(); var channels = new HashSet<int>();
        for (var y = centre.Y - 16; y < centre.Y + 16; y++)
        {
            var sum = 0f;
            for (var x = centre.X - 16; x < centre.X + 16; x++)
            {
                var colour = frame.GetPixel(x, y); sum += (colour.R + colour.G + colour.B) / 3;
                if (Math.Max(colour.R, Math.Max(colour.G, colour.B)) - Math.Min(colour.R, Math.Min(colour.G, colour.B)) > .035f)
                    channels.Add(colour.R > colour.G && colour.R > colour.B ? 0 : colour.G > colour.B ? 1 : 2);
            }
            rows.Add(sum / 32);
        }
        return (rows.Max() - rows.Min(), channels.Count);
    }

    private async Task VerifyCrtPointer(List<string> failures)
    {
        var layer = new CanvasLayer { Layer = 99 }; Client.AddChild(layer);
        var target = new ColorRect { Position = new(94, 110), Size = new(4, 4), Color = Colors.Red, MouseFilter = Control.MouseFilterEnum.Stop };
        layer.AddChild(target); var hits = 0;
        target.GuiInput += input => { if (input is InputEventMouseButton { Pressed: true }) hits++; };
        var crt = WindowField<ColorRect>("crtOverlay"); var copy = WindowField<BackBufferCopy>("crtScreenCopy");
        var preferences = WindowField<ClientPreferences>("preferences");
        preferences.CrtFilter = true; preferences.CrtCurvature = 5; WindowCall("ApplyPreferences");
        foreach (var curve in new[] { 0, 1, 2, 3, 4, 5 })
        foreach (var source in new[] { new Vector2(96, 112), new Vector2(880, 112), new Vector2(96, 540), new Vector2(880, 540) })
        {
            preferences.CrtCurvature = curve; WindowCall("ApplyPreferences"); target.Position = source - new Vector2(2, 2);
            var display = source;
            for (var i = 0; i < 20; i++) display += source - CrtSample(display, curve);
            var before = hits; await MoveMouse(display); MouseButtonAt(display, true); MouseButtonAt(display, false);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (hits != before + 1 || GetViewport().GuiGetHoveredControl() != target || Client.ScreenPoint(GetViewport().GetMousePosition()).DistanceTo(source) > 1.1f)
                failures.Add($"弧面{curve}GUI点击/悬停/轮询偏离：source={source}, display={display}, hits={hits - before}, pointer={GetViewport().GetMousePosition()}");
        }
        var slider = new HSlider { Position = new(710, 110), Size = new(180, 24), MinValue = 0, MaxValue = 100, Step = 1 };
        layer.AddChild(slider);
        foreach (var curve in new[] { 0, 3, 5 })
        {
            preferences.CrtCurvature = curve; WindowCall("ApplyPreferences");
            var start = CrtDisplay(slider.Position + new Vector2(30, 12)); var end = CrtDisplay(slider.Position + new Vector2(144, 12));
            await MoveMouse(start); MouseButtonAt(start, true); await MoveMouse(end, true); MouseButtonAt(end, false);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (slider.Value is < 70 or > 90) failures.Add($"弧面{curve}拖动滑条偏移：{slider.Value}");
        }
        var option = new OptionButton { Position = new(180, 100), Size = new(160, 28) };
        option.AddItem("第一档"); option.AddItem("第二档"); option.AddItem("第三档"); layer.AddChild(option);
        await ClickSelectionControl(option);
        var popup = option.GetPopup();
        if (!popup.Visible) failures.Add("弧面下拉菜单无法开启");
        else
        {
            await MoveMouse(popup.Position + (Vector2)popup.Size / 2); MouseButtonAt(popup.Position + (Vector2)popup.Size / 2, true); MouseButtonAt(popup.Position + (Vector2)popup.Size / 2, false);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (option.Selected != 1) failures.Add("弧面下拉菜单真实鼠标选项偏移"); popup.Hide();
        }
        preferences.CrtFilter = false; preferences.CrtCurvature = 3; WindowCall("ApplyPreferences");
        layer.QueueFree();
    }

    private static Vector2 CrtSample(Vector2 screen, float curvature)
    {
        var sample = CrtProjection.Sample(new(screen.X, screen.Y), (int)curvature);
        return new(sample.X, sample.Y);
    }

    private Vector2 CrtDisplay(Vector2 source)
    {
        var preferences = WindowField<ClientPreferences>("preferences");
        if (!preferences.CrtFilter || preferences.CrtCurvature == 0) return source;
        var display = source;
        for (var i = 0; i < 20; i++) display += source - CrtSample(display, preferences.CrtCurvature);
        return display;
    }

}
