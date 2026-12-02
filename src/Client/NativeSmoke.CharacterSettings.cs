using Godot;
using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyCharacterSettingsAndAutoEquip()
    {
        stage = "character settings and confirmed automatic equipment";
        ClosePolishWindows();
        var original = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(WindowField<ClientPreferences>("preferences")))!;
        var options = new ClientPreferences { Volume = 31, SmartBattle = false, AutoRoam = false };
        if (!(bool)WindowCall("PersistSettings", options)!) throw new Exception("无法保存初始角色设置。");
        var first = State.User!.RealId; var firstClass = State.User.Class;
        var path = WindowField<string>("settingsFile");
        var before = ServiceAssets();
        try
        {
            if (!OS.GetCmdlineUserArgs().Contains("--verify-character-settings-only"))
            {
                var notice = WindowField<VBoxContainer>("itemNotices");
                WindowCall("ShowItemNotice", "获得：透明提示测试", ChatType.System);
                if (notice.GetChildren().OfType<PanelContainer>().Any(panel => panel.GetThemeStylebox("panel") is not StyleBoxEmpty))
                    throw new Exception("右侧提示仍绘制背景或边框。");
                foreach (var (name, type) in new[] { ("embedded_border", "Window"), ("panel", "TooltipPanel"), ("panel", "GameItemTooltip") })
                    if (!FrameHasOpacity(Client.Theme.GetStylebox(name, type)))
                        throw new Exception(type + "背景实际透明度不是20%。");
                await Screenshot("character-notice-transparent");
                var candidate = ClientAutoEquip.Next(State, new HashSet<ulong>()) ?? throw new Exception("隔离夹具没有真实可升级装备。");
                var sourceSlot = Array.FindIndex(State.User.Inventory, item => item?.UniqueID == candidate.Item.UniqueID);
                var worn = State.User.Equipment[candidate.Slot]?.UniqueID ?? 0;
                void OnlyCandidate()
                {
                    var heroExcluded = WindowField<HashSet<ulong>>("autoEquipHeroDismissed"); heroExcluded.Clear();
                    heroExcluded.UnionWith(State.User!.Inventory.Where(item => item != null).Select(item => item.UniqueID));
                    var excluded = WindowField<HashSet<ulong>>("autoEquipDismissed"); excluded.Clear();
                    excluded.UnionWith(State.User!.Inventory.Where(item => item != null && item.UniqueID != candidate.Item.UniqueID).Select(item => item.UniqueID));
                }
                WindowCall("OpenSettings");
                var option = (CheckBox)Client.FindChild("AutoEquip", true, false);
                option.ButtonPressed = true;
                await Until(() => WindowField<ClientPreferences>("preferences").AutoEquip);
                OnlyCandidate(); WindowCall("CloseSettings");
                var dialog = WindowField<ConfirmationDialog>("autoEquipDialog");
                await Until(() => dialog.Visible && WindowField<ulong>("autoEquipItem") == candidate.Item.UniqueID);
                if (!JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(path))!.AutoEquip || !dialog.GetOkButton().Text.Contains("秒"))
                    throw new Exception("自动穿戴选项没有自动保存或缺少倒计时。");
                await VerifyDialogSections(dialog, "auto-equip-countdown");
                dialog.EmitSignal(ConfirmationDialog.SignalName.Canceled);
                await ToSignal(GetTree().CreateTimer(5.3), SceneTreeTimer.SignalName.Timeout);
                if (dialog.Visible || ServiceAssets() != before) throw new Exception("取消后仍穿戴或重复提示同件装备。");
                options.AutoEquip = false; WindowCall("PersistSettings", options);
                options.AutoEquip = true; WindowCall("PersistSettings", options); OnlyCandidate();
                await Until(() => dialog.Visible);
                packets.RemoveAll(packet => packet is S.EquipItem);
                await Until(() => State.User!.Equipment[candidate.Slot]?.UniqueID == candidate.Item.UniqueID);
                if (packets.OfType<S.EquipItem>().Count(packet => packet.UniqueID == candidate.Item.UniqueID && packet.Success && packet.Grid == MirGridType.Inventory) != 1)
                    throw new Exception("5秒后没有通过原TCP且只成功穿戴一次。");
                await Until(() => WindowField<Packet?>("heroItemPending") == null);
                options.AutoEquip = false; WindowCall("PersistSettings", options);
                packets.RemoveAll(packet => packet is S.EquipItem or S.RemoveItem);
                if (worn != 0)
                {
                    Client.Send(new C.EquipItem { Grid = MirGridType.Inventory, UniqueID = worn, To = candidate.Slot });
                    if (!(await Packet<S.EquipItem>()).Success) throw new Exception("无法恢复原穿戴装备。");
                }
                else
                {
                    Client.Send(new C.RemoveItem { Grid = MirGridType.Inventory, UniqueID = candidate.Item.UniqueID, To = sourceSlot });
                    if (!(await Packet<S.RemoveItem>()).Success) throw new Exception("无法恢复原空装备槽。");
                }
                if (ServiceAssets() != before) throw new Exception("穿戴及恢复后装备编号、数量、格位或金币改变。");
                GD.Print("PASS native automatic equipment: option persistence, transparent notices, 50% prompts, cancel/no retry, 5-second original TCP equip once, exact original assets restored.");
            }
            await LogoutSettingsTest();
            if (State.Characters.All(role => role.Name != "PrefScope"))
            {
                Client.Send(new C.NewCharacter { Name = "PrefScope", Class = MirClass.Taoist, Gender = MirGender.Female });
                await Packet<S.NewCharacterSuccess>();
            }
            var alternate = State.Characters.Single(role => role.Name == "PrefScope");
            Client.Send(new C.StartGame { CharacterIndex = alternate.Index });
            await Until(() => State.User?.RealId == alternate.Index && !Client.World.Loading);
            var alternatePath = WindowField<string>("settingsFile"); var loaded = WindowField<ClientPreferences>("preferences");
            if (alternatePath == path || loaded.Volume != 100 || loaded.AutoEquip || loaded.AutoPoison || !loaded.SmartBattle)
                throw new Exception($"新角色设置隔离错误：samePath={alternatePath == path}, volume={loaded.Volume}, equip={loaded.AutoEquip}, poison={loaded.AutoPoison}, smart={loaded.SmartBattle}。");
            WindowCall("OpenSettings");
            if (WindowField<MirClass>("settingsClass") != MirClass.Taoist) throw new Exception("新角色职业页仍使用上个职业。");
            WindowField<TabContainer>("settingsTabs").CurrentTab = 4; await Screenshot("settings-alternate-profession");
            WindowCall("CloseSettings");
            var alternateOptions = new ClientPreferences { Volume = 77, AutoPoison = true, AutoSummon = true };
            WindowCall("PersistSettings", alternateOptions);
            await LogoutSettingsTest();
            Client.Send(new C.StartGame { CharacterIndex = (int)first });
            await Until(() => State.User?.RealId == first && State.Hero != null && !Client.World.Loading);
            loaded = WindowField<ClientPreferences>("preferences");
            if (WindowField<string>("settingsFile") != path || loaded.Volume != 31 || loaded.AutoPoison || loaded.AutoEquip || State.User!.Class != firstClass)
                throw new Exception("切回原角色未恢复其独立设置。");
            var savedAlternate = JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(alternatePath))!;
            if (savedAlternate.Volume != 77 || !savedAlternate.AutoPoison || !savedAlternate.AutoSummon || ServiceAssets() != before)
                throw new Exception("另一角色设置被覆盖，或切换改变了原角色资产。");
            GD.Print("PASS native character settings: actual original TCP second Taoist character, clean defaults/class page, separate saved files, original role settings/assets restored across logout/login.");
            File.WriteAllText(Argument("--services-record"), ServiceAssets());
        }
        finally
        {
            WindowCall("CancelAutoEquip", false); WindowCall("CloseSettings");
            if (State.User?.RealId == first) WindowCall("PersistSettings", original);
        }
    }

    private async Task LogoutSettingsTest()
    {
        var deadline = Environment.TickCount64 + 35000;
        while (true)
        {
            packets.RemoveAll(packet => packet is S.LogOutSuccess or S.LogOutFailed);
            Client.Send(new C.LogOut());
            await Until(() => packets.Any(packet => packet is S.LogOutSuccess or S.LogOutFailed));
            if (packets.Any(packet => packet is S.LogOutSuccess)) return;
            if (Environment.TickCount64 > deadline) throw new TimeoutException("原退出保护未结束。");
            await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
        }
    }
}
