using Godot;
using C = ClientPackets;
using S = ServerPackets;
using Point = System.Drawing.Point;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyStageGameplay()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_DATA_ROOT") ?? "").Contains("mir2-stage.", StringComparison.Ordinal) || AssetsPortIsDefault())
            throw new InvalidOperationException("透视走图检查必须使用隔离版本和端口。");
        stage = "透视舞台原TCP注册建角";
        await Until(() => Client.HandshakeReady);
        Client.Register("StageView", "Native123"); await Packet<S.LoginSuccess>();
        Client.Send(new C.NewCharacter { Name = "StageWarrior", Class = MirClass.Warrior, Gender = MirGender.Male });
        await Packet<S.NewCharacterSuccess>();
        Client.Send(new C.StartGame { CharacterIndex = State.Characters.Single().Index });
        await Until(() => State.User != null && !Client.World.Loading);
        var panel = SettingsPanel(); panel.GetChildren().OfType<TabContainer>().Single().CurrentTab = 6;
        foreach (var name in new[] { "PerspectiveStage", "ObjectVisualHeight", "ContactShadows", "AtmosphericPerspective", "DepthOfField" })
            await ClickSelectionControl((CheckBox)panel.FindChild(name, true, false));
        CloseSettingsPanel(panel);
        await Until(() => Client.World.PerspectiveStage && Client.World.ContactShadows && Client.World.AtmosphericPerspective && Client.World.DepthOfField);
        var start = State.User!.Location; var map = State.Map!.MapIndex;
        var assets = StageAssetSnapshot();
        var last = start;
        foreach (var desired in new[] { new Point(start.X - 3, start.Y - 2), new Point(start.X + 1, start.Y - 3), start })
        {
            await ToSignal(GetTree().CreateTimer(.65), SceneTreeTimer.SignalName.Timeout);
            // 夹具含真实巡逻怪，选当前空闲可达格，不能假定固定坐标一直无人占用。
            var target = Enumerable.Range(-3, 6).SelectMany(x => Enumerable.Range(-3, 6).Select(y => new Point(start.X + x, start.Y + y)))
                .OrderBy(point => Functions.MaxDistance(point, desired)).First(point => Client.World.PathTo(point).Length > 1 &&
                    Client.World.ActorAt(ProjectStagePixel(Client.World.Screen(point) + new Vector2(24, 16), Client.World)) == null);
            stage = "透视真实鼠标走到原格 " + target;
            var pointer = ProjectStagePixel(Client.World.Screen(target) + new Vector2(24, 16), Client.World);
            if (Client.World.CellAt(pointer) != target || Client.World.ActorAt(pointer) != null) throw new Exception("透视点击落点错误或被实体遮挡。");
            await MoveMouse(pointer); MouseButtonAt(pointer, true); MouseButtonAt(pointer, false);
            await Until(() => State.User.Location == target);
            last = target;
            if (State.Map?.MapIndex != map || StageAssetSnapshot() != assets) throw new Exception("透视点击错误切图或改变资产。");
        }
        await Screenshot("stage-gameplay");
        panel = SettingsPanel();
        await VerifyGraphicsSettingsPage(panel);
        var curvature = (OptionButton)panel.FindChild("CrtCurvature", true, false);
        var strength = (OptionButton)panel.FindChild("CrtStrength", true, false);
        SelectSetting(curvature, 0); SelectSetting(strength, 4); CloseSettingsPanel(panel);
        await Until(() => WindowField<ClientPreferences>("preferences") is { CrtFilter: true, CrtStrength: 5, CrtCurvature: 0 });
        await Screenshot("stage-gameplay-crt");
        panel = SettingsPanel(); SelectSetting(curvature, 5); CloseSettingsPanel(panel);
        await Until(() => Environment.TickCount64 - State.Me!.MotionTime > Actor.MoveDuration + 30);
        var current = State.User!.Location;
        var curvedTarget = Enumerable.Range(-2, 5).SelectMany(x => Enumerable.Range(-2, 5).Select(y => new Point(current.X + x, current.Y + y)))
            .First(point => point != current && Client.World.PathTo(point).Length > 1 && Client.World.ActorAt(ProjectStagePixel(Client.World.Screen(point) + new Vector2(24, 16), Client.World)) == null);
        var curvedPointer = CrtDisplay(ProjectStagePixel(Client.World.Screen(curvedTarget) + new Vector2(24, 16), Client.World));
        await MoveMouse(curvedPointer); MouseButtonAt(curvedPointer, true); MouseButtonAt(curvedPointer, false);
        await Until(() => State.User.Location == curvedTarget); last = curvedTarget;
        if (StageAssetSnapshot() != assets) throw new Exception("CRT透视组合鼠标走图改变资产。");
        panel = SettingsPanel(); Setting(panel, "CRT").ButtonPressed = false; CloseSettingsPanel(panel);
        Client.Send(new C.LogOut()); await Packet<S.LogOutSuccess>();
        await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
        Client.Send(new C.StartGame { CharacterIndex = State.Characters.Single().Index });
        await Until(() => State.User != null && !Client.World.Loading);
        if (!Client.World.PerspectiveStage || !Client.World.ObjectVisualHeight || !Client.World.DepthOfField || StageAssetSnapshot() != assets || State.User!.Location != last)
            throw new Exception("重进角色没有保留空间感设置、位置或资产。");
        GD.Print("PASS native stage gameplay: actual TCP register/entry, real projected mouse clicks to three authoritative cells plus maximum-curve CRT cell, graphics CRT controls, relog and unchanged asset IDs/count/gold.");
        await Client.Quit();
    }

    private string StageAssetSnapshot() => System.Text.Json.JsonSerializer.Serialize(new {
        State.User!.Gold,
        Items = State.User.Inventory.Select(item => item == null ? "-" : $"{item.UniqueID}:{item.Count}") });
}
