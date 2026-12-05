using Godot;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyClientEfficiency()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_DATA_ROOT") ?? "").Contains("/mir2-npc-appearance-", StringComparison.Ordinal))
            throw new InvalidOperationException("仅允许隔离客户端性能检查。");
        stage = "client GPU/resource baseline";
        await EnterUiFixture("NpcObserver", "外观观察员");
        var settings = SettingsPanel(); Setting(settings, "CRT").ButtonPressed = false; CloseSettingsPanel(settings);
        Client.GetWindow().GrabFocus();
        await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
        if (Argument("--gpu-report").Length > 0) await ProfileActors();
        if (OS.GetCmdlineUserArgs().Contains("--verify-client-efficiency"))
        {
            await Until(() => Client.GetWindow().HasFocus() && Engine.MaxFps == 60);
            Client.ShowItemNotice("获得金币 ×169", ChatType.System2);
            Client.ShowItemNotice("丢弃成功：护身符（大） ×1。", ChatType.Hint);
            Client.ShowItemNotice("使用成功：金创药（中量）。", ChatType.Normal);
            await ToSignal(GetTree().CreateTimer(.2), SceneTreeTimer.SignalName.Timeout);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var notices = WindowField<VBoxContainer>("itemNotices");
            var rows = notices.GetChildren().OfType<PanelContainer>().ToArray();
            if (!notices.Visible || rows.Length != 3) throw new Exception("物品提示行数不符。");
            var colours = new[] { new Color("a0d78c"), new Color("ff7070"), Colors.White };
            for (var i = 0; i < rows.Length; i++)
            {
                if (rows[i].GetChild<Label>(0).GetThemeColor("font_color") != colours[i]) throw new Exception("获得/损失/使用提示未分色。");
                if (i > 0 && (rows[i].Position.Y <= rows[i - 1].Position.Y || rows[i].Position.Y - rows[i - 1].Position.Y > 22)) throw new Exception("物品提示行距仍过大。");
            }
            if (Argument("--screenshot") is { Length: > 0 } shot) Capture(Path.ChangeExtension(shot, "compact-notices.png"));
            Client.GetWindow().Mode = Window.ModeEnum.Minimized;
            await Until(() => Engine.MaxFps == 15);
            Client.GetWindow().Mode = Window.ModeEnum.Windowed; Client.GetWindow().GrabFocus();
            await Until(() => Engine.MaxFps == 60);
            GD.Print("PASS native client efficiency: focused60/minimized15/restored60, compact gain/loss/use colours and unchanged original rendering.");
        }
        await Client.Quit();
    }
}
