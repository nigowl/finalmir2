using Godot;
using System.Text.Json;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyGameplayRecycle()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").StartsWith("/private/tmp/mir2-gameplay-world.", StringComparison.Ordinal) || AssetsPortIsDefault())
            throw new InvalidOperationException("回收验收只允许隔离版本。");
        stage = "真实TCP通用武器用途回收";
        await Until(() => Client.HandshakeReady); Client.Login("RecycleMage", "Native123"); await Packet<ServerPackets.LoginSuccess>();
        Client.Send(new ClientPackets.StartGame { CharacterIndex = State.Characters.Single().Index });
        await Until(() => State.User != null && !Client.World.Loading && Client.Assets.SupportsItemRecycling);
        string Assets() => JsonSerializer.Serialize(new { State.User!.Gold, Bag = State.User.Inventory.Where(item => item != null).Select(item => new { item.UniqueID, item.ItemIndex, item.Count, item.CurrentDura, item.MaxDura, item.Identified, item.EquipmentQuality, Added = item.AddedStats.Values.ToArray() }) });
        var record = Argument("--smoke-record"); if (record.Length == 0) throw new InvalidOperationException("需要资产记录路径。");
        if (OS.GetCmdlineUserArgs().Contains("--verify-recycle-saved"))
        {
            if (Assets() != File.ReadAllText(record)) throw new Exception("完整重启后金币或保留装备发生改变。");
            var saved = WindowField<ClientPreferences>("preferences");
            if (!saved.AutoSell || !saved.RecycleWeakerEquipment || !saved.RecycleOtherClassEquipment) throw new Exception("回收选择未持久保存。");
        }
        else
        {
            var original = State.User!.Inventory.Where(item => item != null).ToArray();
            if (original.Length != 8) throw new Exception("回收夹具不完整。");
            var recycle = original.Take(3).ToArray(); var keep = original.Skip(3).Select(item => item.UniqueID).ToArray(); var gold = State.User.Gold;
            var panel = SettingsPanel(); WindowField<TabContainer>("settingsTabs").CurrentTab = 5;
            ((CheckBox)panel.FindChild("RecycleWeakerEquipment", true, false)).ButtonPressed = true;
            ((CheckBox)panel.FindChild("RecycleOtherClassEquipment", true, false)).ButtonPressed = true;
            ((CheckBox)panel.FindChild("AutoRecycle", true, false)).ButtonPressed = true;
            await Until(() => recycle.All(item => State.User.Inventory.All(current => current?.UniqueID != item.UniqueID)));
            await ToSignal(GetTree().CreateTimer(2), SceneTreeTimer.SignalName.Timeout);
            var results = packets.OfType<ServerPackets.RecycleItemResult>().ToArray();
            if (results.Length != 3 || results.Any(result => !result.Success) || !results.Select(result => result.UniqueID).Order().SequenceEqual(recycle.Select(item => item.UniqueID).Order()) ||
                State.User.Gold != gold + results.Sum(result => (long)result.Gold) || !State.User.Inventory.Where(item => item != null).Select(item => item.UniqueID).Order().SequenceEqual(keep.Order()))
                throw new Exception("自动回收数量、唯一编号、金币回执或装备保护不符。");
            await Screenshot("purpose-recycle"); File.WriteAllText(record, Assets());
            WindowCall("CloseSettings");
        }
        GD.Print("PASS native purpose recycling: real TCP recycled 屠龙/炼狱/裁决, exact result IDs/gold; own-class, 三修, hidden, quality and enhanced gear protected; settings/restart checked.");
        await Client.Quit();
    }
    private async Task VerifyEquipmentRecycleSettings()
    {
        stage = "equipment recycle settings and persistence";
        var original = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(WindowField<ClientPreferences>("preferences")))!;
        var before = ServiceAssets(); var previousScan = WindowField<long>("nextRecycleScan");
        SetWindowField("nextRecycleScan", long.MaxValue / 2);
        try
        {
            var panel = SettingsPanel(); var tabs = WindowField<TabContainer>("settingsTabs"); tabs.CurrentTab = 5;
            var automatic = (CheckBox)panel.FindChild("AutoRecycle", true, false);
            var weaker = (CheckBox)panel.FindChild("RecycleWeakerEquipment", true, false);
            var other = (CheckBox)panel.FindChild("RecycleOtherClassEquipment", true, false);
            var qualityProtection = (CheckBox)panel.FindChild("RecycleEquipmentQualityProtection", true, false);
            var quality = (OptionButton)panel.FindChild("RecycleEquipmentProtectAboveQuality", true, false);
            automatic.ButtonPressed = false; WindowCall("RefreshEquipmentRecycleSettings");
            if (!weaker.Disabled || !other.Disabled) throw new Exception("未开启自动回收时子选项仍可操作。");
            automatic.ButtonPressed = true;
            if (weaker.Disabled || other.Disabled) throw new Exception("开启自动回收后子选项仍被禁用。");
            weaker.ButtonPressed = true; other.ButtonPressed = true;
            qualityProtection.ButtonPressed = true; quality.Select(3); quality.EmitSignal(OptionButton.SignalName.ItemSelected, 3);
            await Until(() => WindowField<ClientPreferences>("preferences") is { AutoSell: true, RecycleWeakerEquipment: true, RecycleOtherClassEquipment: true, RecycleEquipmentQualityProtection: true, RecycleEquipmentProtectAboveQuality: EquipmentGrade.Excellent });
            var saved = JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(WindowField<string>("settingsFile")))!;
            var table = (Control)panel.FindChild("ItemRuleTable", true, false);
            var tablePage = table.GetParent<Control>();
            var equip = (CheckBox)panel.FindChild("AutoEquip", true, false);
            var search = (Control)panel.FindChild("ItemRuleSearch", true, false);
            var owned = (CheckBox)panel.FindChild("ItemRuleOwnedOnly", true, false);
            if (!saved.RecycleWeakerEquipment || !saved.RecycleOtherClassEquipment || !saved.RecycleEquipmentQualityProtection || saved.RecycleEquipmentProtectAboveQuality != EquipmentGrade.Excellent || quality.ItemCount != 5 || quality.Size.X > 210 ||
                qualityProtection.Position.X != other.Position.X || other.Position.X != owned.Position.X ||
                qualityProtection.GetRect().End.X > quality.Position.X || quality.GetRect().End.X > 400 || search.GetRect().End.X > owned.Position.X ||
                weaker.Position.Y != other.Position.Y || qualityProtection.Position.Y != automatic.Position.Y || qualityProtection.Position.X <= automatic.Position.X || table.Position.Y != 123 || table.Size.Y < 116 ||
                equip.Position.Y != 59 || equip.GetRect().End.Y > search.Position.Y || search.GetRect().End.Y > table.Position.Y ||
                tablePage.Size.Y - table.GetRect().End.Y > 10 ||
                weaker.GetRect().End.X > other.Position.X || !tabs.GetChild<Control>(5).GetGlobalRect().Encloses(table.GetGlobalRect()))
                throw new Exception($"装备回收选项未保存或设置布局重叠/越界：列表={table.GetRect()}，页签={tablePage.Size}，自动穿戴={equip.GetRect()}，搜索={search.GetRect()}，弱={weaker.GetRect()}，异={other.GetRect()}，品质={quality.GetRect()}，保护={qualityProtection.GetRect()}，主开关={automatic.GetRect()}，saved={saved.RecycleWeakerEquipment}/{saved.RecycleOtherClassEquipment}/{saved.RecycleEquipmentQualityProtection}/{saved.RecycleEquipmentProtectAboveQuality}，包含={tabs.GetChild<Control>(5).GetGlobalRect().Encloses(table.GetGlobalRect())}。");
            qualityProtection.ButtonPressed = false; WindowCall("RefreshEquipmentRecycleSettings");
            await Until(() => !WindowField<ClientPreferences>("preferences").RecycleEquipmentQualityProtection);
            if (!quality.Disabled || JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(WindowField<string>("settingsFile")))!.RecycleEquipmentQualityProtection)
                throw new Exception("关闭品质保护后仍启用品质门槛或未保存开关。");
            qualityProtection.ButtonPressed = true;
            await Until(() => WindowField<ClientPreferences>("preferences").RecycleEquipmentQualityProtection);
            await Screenshot("equipment-recycle-settings");
            qualityProtection.ButtonPressed = false; automatic.ButtonPressed = false;
            await Until(() => !WindowField<ClientPreferences>("preferences").AutoSell);
            WindowCall("CloseSettings"); WindowCall("OpenSettings");
            if (!weaker.Disabled || !other.Disabled || !weaker.ButtonPressed || !other.ButtonPressed) throw new Exception("关闭自动回收丢失子选项或重开未保持禁用。");
            if (quality.Selected != 3 || qualityProtection.ButtonPressed || !quality.Disabled) throw new Exception("重新打开设置后品质保护开关或档位丢失。");
            if (ServiceAssets() != before) throw new Exception("设置验证改变了角色资产。");
            GD.Print("PASS native equipment recycle settings: compact independent options, disableable quality protection, automatic persistence/reopen, saved selections retained and no asset changes.");
        }
        finally
        {
            SetWindowField("nextRecycleScan", previousScan);
            WindowField<Godot.Timer>("settingsSaveTimer").Stop(); WindowCall("PersistSettings", original);
            WindowCall("OpenSettings"); WindowCall("CloseSettings");
        }
    }
}
