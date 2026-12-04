using Godot;
using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task OpenCombinedShop(string caption)
    {
        WindowCall("CloseItemService");
        var actor = State.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant && actor.Name == "Native Shop");
        packets.RemoveAll(packet => packet is S.NPCResponse); Client.SelectTarget(actor.Id); await Packet<S.NPCResponse>();
        LinkButton? link = null;
        await Until(() => (link = Client.FindChild("NpcText", true, false).FindChildren("*", "LinkButton", true, false).OfType<LinkButton>()
            .FirstOrDefault(button => button.GetMeta("npc_caption", "").AsString().StartsWith(caption, StringComparison.Ordinal) && button.IsVisibleInTree())) != null);
        await ClickSelectionControl(link!);
    }

    private async Task VerifyGameInteractions()
    {
        stage = "combined NPC shop view/sell/repair"; var assets = ServiceAssets();
        await OpenCombinedShop("买入 ");
        await Until(() => packets.OfType<S.NPCGoods>().Any() && packets.OfType<S.NPCSell>().Any());
        if (!WindowField<Control>("npc").Visible || WindowField<Control>("repairPanel").Visible || !Client.FindChildren("GoodsGroup", "Button", true, false).Any())
            throw new Exception("查看商店被原BUYSELL的卖出通知覆盖。");
        await VerifyNpcGoods(packets.OfType<S.NPCGoods>().Last());
        await Screenshot("npc-combined-shop");
        await OpenCombinedShop("卖出 武器"); await Until(() => WindowField<Control>("repairPanel").Visible);
        if (WindowField<PanelType?>("shopMode") != PanelType.Sell) throw new Exception("卖出入口没有打开原卖出服务。");
        await Screenshot("npc-combined-sell");
        await OpenCombinedShop("修理 武器"); await Until(() => WindowField<Control>("repairPanel").Visible);
        if (WindowField<PanelType?>("shopMode") != PanelType.Repair || ServiceAssets() != assets) throw new Exception("修理入口或取消资产保持错误。");
        WindowCall("CloseItemService"); WindowField<Control>("npc").Hide();
        await VerifySelectionStyles();
        await VerifySettingsDescriptions();
        await MoveMouse(new Vector2(500, 400)); await Screenshot("hud-shortcuts-refined");
        if (ServiceAssets() != assets) throw new Exception("商店、说明或界面检查改变资产。");
        File.WriteAllText(Argument("--services-record"), ServiceAssets());
        GD.Print("PASS native interactions: original BUYSELL view remains shop, separate sell/repair, standardized links, compact labels/help click without toggling, five professions, new settings persistence and unchanged assets.");
    }

    private async Task VerifySettingsDescriptions()
    {
        stage = "setting descriptions and three combat choices";
        var original = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(WindowField<ClientPreferences>("preferences")))!;
        var originalClass = State.User!.Class;
        try
        {
            var panel = SettingsPanel(); var tabs = WindowField<TabContainer>("settingsTabs");
            for (var page = 0; page < 6; page++)
            {
                tabs.CurrentTab = page; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var checks = tabs.GetChild<Control>(page).FindChildren("*", "CheckBox", true, false).OfType<CheckBox>().ToArray();
                if (checks.Any(check => check.Text.Contains('（') || check.Text.Contains('(') || check.GetNodeOrNull<TextureButton>("SettingHelp") == null))
                    throw new Exception("设置仍有括号文案或缺少感叹号说明。");
                var icons = tabs.GetChild<Control>(page).FindChildren("SettingHelp", "TextureButton", true, false).OfType<TextureButton>().ToArray();
                if (icons.Length != checks.Length || icons.Any(icon => icon.Size != new Vector2(12, 12) ||
                    Math.Abs(icon.GetRect().GetCenter().Y - icon.GetParent<Control>().Size.Y / 2) > .5f))
                    throw new Exception("设置说明不是独立12px小图标、垂直未居中或同一组选项重复显示。");
                var check = checks.First(control => control.IsVisibleInTree()); var before = check.ButtonPressed;
                await ClickSelectionControl(check.GetNode<TextureButton>("SettingHelp"));
                var help = WindowField<AcceptDialog>("settingsHelp"); await Until(() => help.Visible);
                if (help.DialogText.Length < 12 || check.ButtonPressed != before) throw new Exception("说明为空或点击说明改变了选项。");
                if (page == 2) await Screenshot("settings-description");
                await ClickSelectionControl(help.GetOkButton()); await Until(() => !help.Visible);
                if (page != 4) await Screenshot("settings-page-" + page);
            }
            tabs.CurrentTab = 4;
            foreach (var job in Enum.GetValues<MirClass>())
            {
                State.User.Class = job; WindowCall("FillClassSettings");
                var smart = WindowField<CheckBox?>("smartBattle"); if (smart != null) smart.ButtonPressed = false;
                if (job == MirClass.Taoist && WindowField<OptionButton?>("summonSkill") is { } summon && summon.Size.X > 220)
                    throw new Exception("职业召唤技能下拉框过宽，没有按选项文本自适应。");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (WindowField<Control>("classSettings").FindChildren("*", "CheckBox", true, false).OfType<CheckBox>()
                    .Any(check => check.Text.Contains('（') || check.GetNodeOrNull<TextureButton>("SettingHelp") == null)) throw new Exception("职业选项说明未统一。");
            }
            State.User.Class = originalClass; WindowCall("FillClassSettings"); tabs.CurrentTab = 2;
            foreach (var name in new[] { "autoRetaliate", "attackPlayers", "skipOwnedMonsters" }) WindowField<CheckBox>(name).ButtonPressed = true;
            WindowCall("SaveSettings"); WindowCall("CloseSettings"); WindowCall("OpenSettings");
            var saved = JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(WindowField<string>("settingsFile")))!;
            if (!saved.AutoRetaliate || !saved.AttackPlayers || !saved.SkipOwnedMonsters ||
                new[] { "autoRetaliate", "attackPlayers", "skipOwnedMonsters" }.Any(name => !WindowField<CheckBox>(name).ButtonPressed))
                throw new Exception("新增挂机选项未保存或重开丢失。");
            await Screenshot("settings-battle-options");
        }
        finally
        {
            State.User.Class = originalClass; WindowField<Godot.Timer>("settingsSaveTimer").Stop();
            WindowField<AcceptDialog>("settingsHelp").Hide(); WindowCall("PersistSettings", original); WindowCall("OpenSettings"); WindowCall("CloseSettings");
        }
    }
}
