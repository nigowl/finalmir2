using System.Text.Json;
using Crystal.Native;
using Godot;
using C = ClientPackets;

public partial class Main
{
    private ClientPreferences preferences = new();
    private Control settingsDialog = null!;
    private TabContainer settingsTabs = null!;
    private HSlider volumeSlider = null!;
    private Label volumeValue = null!, settingsHint = null!;
    private CheckBox npcNames = null!, monsterNames = null!, autoHp = null!, autoMp = null!, autoRandom = null!, autoTown = null!, noMonsterRandom = null!, autoRoam = null!;
    private CheckBox crtFilter = null!;
    private CheckBox contactShadows = null!, atmosphericPerspective = null!, depthOfField = null!, perspectiveStage = null!, objectVisualHeight = null!;
    private CheckBox soundEnabled = null!, healthBars = null!, movementMode = null!;
    private CheckBox itemNames = null!, playerNames = null!;
    private CheckBox autoPickup = null!, autoSell = null!;
    private CheckBox autoRetaliate = null!, attackPlayers = null!, skipOwnedMonsters = null!;
    private CheckBox offlineHosting = null!;
    private Label offlineHostingInfo = null!;
    private OptionButton crtStrength = null!, crtCurvature = null!;
    private ConfirmationDialog resetSettingsDialog = null!;
    private SpinBox hpPercent = null!, mpPercent = null!, randomPercent = null!, townPercent = null!;
    private Godot.Timer settingsSaveTimer = null!;
    private bool loadingSettings;
    private Texture2D checkedIcon = null!, uncheckedIcon = null!;
    private string settingsFile = "";

    private void BuildSettings()
    {
        settingsBaseFile = Environment.GetEnvironmentVariable("MIR2_CLIENT_SETTINGS") ?? ProjectSettings.GlobalizePath("user://settings.json");
        var error = "";
        ApplyPreferences();
        checkedIcon = CheckIcon(true); uncheckedIcon = CheckIcon(false);
        settingsDialog = Panel(game, 248, 112, 440, 350); settingsDialog.Hide();
        WindowTitle(settingsDialog, "游戏设置", 370);
        ArtButton(settingsDialog, "Prguse2", 360, 413, 3, "关闭设置", CloseSettings);
        settingsTabs = new TabContainer { Position = new Vector2(10, 32), Size = new Vector2(420, 264) }; settingsDialog.AddChild(settingsTabs);
        var basic = SettingsPage("基础"); var protection = SettingsPage("保护"); var battle = SettingsPage("挂机");
        var hosting = SettingsPage("托管");
        classSettings = SettingsPage("职业");
        var items = SettingsPage("物品");
        var graphics = SettingsPage("画面");
        perspectiveStage = SettingToggle(graphics, "透视舞台（仅室外）", 8); perspectiveStage.Name = "PerspectiveStage";
        objectVisualHeight = SettingToggle(graphics, "物件视觉高度", 38); objectVisualHeight.Name = "ObjectVisualHeight";
        contactShadows = SettingToggle(graphics, "接触阴影", 68); contactShadows.Name = "ContactShadows";
        atmosphericPerspective = SettingToggle(graphics, "远景空气感", 98); atmosphericPerspective.Name = "AtmosphericPerspective";
        depthOfField = SettingToggle(graphics, "移轴景深", 128); depthOfField.Name = "DepthOfField";
        Text(graphics, "视觉高度需配合透视舞台，关闭可恢复原画面。", 12, 200, 390).AddThemeFontSizeOverride("font_size", 10);
        soundEnabled = SettingToggle(basic, "音量", 8); soundEnabled.Name = "SoundEnabled"; soundEnabled.Size = new Vector2(76, 28);
        soundEnabled.TooltipText = "勾选后启用背景音乐和音效，使用右侧滑条调整音量；取消勾选即静音，保留音量以便恢复。";
        volumeSlider = new HSlider { Position = new Vector2(92, 10), Size = new Vector2(230, 24), MinValue = 0, MaxValue = 100, Step = 1 }; basic.AddChild(volumeSlider);
        volumeValue = Text(basic, "", 336, 8, 58);
        soundEnabled.Toggled += _ => RefreshVolume();
        volumeSlider.ValueChanged += _ => { RefreshVolume(); SettingsChanged(); };
        playerNames = SettingToggle(basic, "显示玩家名称", 38); playerNames.Name = "ShowPlayerNames";
        npcNames = SettingToggle(basic, "显示 NPC 名称", 66);
        monsterNames = SettingToggle(basic, "显示怪物名称（关闭后仅悬停/选中显示）", 94);
        itemNames = SettingToggle(basic, "显示物品名称（地面；关闭后悬停仍显示）", 122);
        healthBars = SettingToggle(basic, "显示血条", 150); healthBars.Name = "ShowHealthBars";
        healthBars.TooltipText = "显示可见人物、英雄、怪物及召唤物的血条和实际血量。";
        movementMode = SettingToggle(basic, "走跑互换", 178); movementMode.Name = "MovementMode";
        movementMode.TooltipText = "默认左键行走、右键奔跑；选中后左键奔跑、右键行走。";
        crtFilter = SettingToggle(graphics, "CRT 滤镜", 162);
        crtFilter.TooltipText = "模拟CRT屏幕的弧面、扫描线、RGB色散、荧光晕和暗角。右侧弧面0级为平面、1–5级递增；扫描线1–5级独立调整强度。";
        crtFilter.Size = new Vector2(108, 28);
        crtCurvature = new OptionButton { Name = "CrtCurvature", FitToLongestItem = true, Position = new Vector2(124, 162), CustomMinimumSize = new Vector2(128, 28), TooltipText = "弧面强度；0级为平面，1–5级递增。" };
        for (var level = 0; level <= 5; level++) crtCurvature.AddItem($"弧面 {level} 级");
        graphics.AddChild(crtCurvature); crtCurvature.Size = new Vector2(128, 28); crtCurvature.ItemSelected += _ => SettingsChanged();
        crtStrength = new OptionButton { Name = "CrtStrength", FitToLongestItem = true, Position = new Vector2(262, 162), CustomMinimumSize = new Vector2(128, 28), TooltipText = "扫描线强度；1–5级递增，独立于弧面。" };
        for (var level = 1; level <= 5; level++) crtStrength.AddItem($"扫描线 {level} 级");
        graphics.AddChild(crtStrength); crtStrength.Size = new Vector2(128, 28); crtStrength.ItemSelected += _ => SettingsChanged();
        autoHp = ProtectionRow(protection, "自动喝红", 12, out hpPercent);
        autoMp = ProtectionRow(protection, "自动喝蓝", 51, out mpPercent);
        autoRandom = ProtectionRow(protection, "自动随机", 90, out randomPercent);
        autoTown = ProtectionRow(protection, "自动回城", 129, out townPercent);
        Text(protection, "随机/回城使用背包卷轴；回城优先，同次低血量仅一次。\n拒绝或超时后暂停，重新开启保护或挂机可恢复。", 12, 176, 390).AddThemeFontSizeOverride("font_size", 10);
        noMonsterRandom = SettingToggle(battle, "无怪随机（等待 3 秒，消耗随机卷）", 12);
        autoRoam = SettingToggle(battle, "无怪跑图（当前地图；无随机卷时也可跑图）", 48);
        autoRoam.TooltipText = "探索远处、近期少到访区域，战斗/拣取后继续原路线。技能组合由职业页统一控制。";
        autoPickup = SettingToggle(battle, "自动拣取", 84); autoPickup.Name = "AutoPickup";
        autoPickup.TooltipText = "挂机时自动拣取；在物品页逐项勾选要拣取的物品。";
        autoRetaliate = SettingToggle(battle, "自动反击", 120); autoRetaliate.Name = "AutoRetaliate";
        attackPlayers = SettingToggle(battle, "主动攻击玩家", 156); attackPlayers.Name = "AttackPlayers";
        skipOwnedMonsters = SettingToggle(battle, "不打已归属怪", 192); skipOwnedMonsters.Name = "SkipOwnedMonsters";
        offlineHosting = new CheckBox { Name = "OfflineHosting", Text = "下线后继续托管发展", TooltipText = "下线或断线后，陪玩进程会使用当前账号登录此角色；重新登录会接管角色，必要时等待原连接退出后重试。服务器设置最长时长和并发人数。", Position = new Vector2(8, 12), Size = new Vector2(390, 32), FocusMode = FocusModeEnum.None };
        StyleCheckBox(offlineHosting); offlineHosting.Toggled += enabled => { if (!loadingSettings) SendOfflineHosting(enabled); };
        hosting.AddChild(offlineHosting); offlineHosting.Size = new Vector2(390, 32);
        AddSettingHelp(offlineHosting, "下线后继续托管发展", offlineHosting.TooltipText);
        offlineHostingInfo = Text(hosting, "托管会让陪玩进程登录此真实账号和角色。", 8, 55, 392);
        offlineHostingInfo.Size = new Vector2(392, 48); offlineHostingInfo.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        offlineHostingInfo.AddThemeFontSizeOverride("font_size", 10);
        BuildItemSettings(items);
        BuildSettingsHelp();
        Button(settingsDialog, "重置", 342, 319, 72, ResetSettingsConfirmation).Name = "ResetSettings";
        resetSettingsDialog = new ConfirmationDialog { Name = "ResetSettingsConfirmation", Title = "重置游戏设置",
            DialogText = "将当前角色的游戏设置恢复为默认值并自动保存？\n音量、显示、保护、物品和职业辅助均会重置，离线托管也会关闭，当前挂机会停止。" };
        game.AddChild(resetSettingsDialog);
        resetSettingsDialog.GetOkButton().Text = "重置"; resetSettingsDialog.GetCancelButton().Text = "取消";
        resetSettingsDialog.Confirmed += ResetSettings;
        settingsHint = Text(settingsDialog, "", 26, 319, 300); settingsHint.Name = "SettingsNotice";
        settingsHint.Size = new Vector2(300, 26); settingsHint.ClipText = true; settingsHint.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        settingsHint.MouseFilter = MouseFilterEnum.Pass;
        settingsHint.AddThemeFontSizeOverride("font_size", 10); SettingsNotice(error.Length > 0 ? error : "更改后自动保存。");
        settingsSaveTimer = new Godot.Timer { OneShot = true, WaitTime = .2 }; settingsDialog.AddChild(settingsSaveTimer);
        settingsSaveTimer.Timeout += () => SaveSettings();
        ArtButton(game, "Prguse", 1912, 997, 692, "游戏设置", ToggleSettings);
        Draggable(settingsDialog);
    }

    private void SendOfflineHosting(bool enabled)
    {
        Send(new C.OfflineHostingRequest { Enabled = enabled });
    }

    private Control SettingsPage(string title)
    {
        var page = new Control { Name = title }; settingsTabs.AddChild(page); return page;
    }

    private CheckBox SettingToggle(Control parent, string text, float y)
    {
        var label = System.Text.RegularExpressions.Regex.Replace(text, @"[（(][^）)]*[）)]", "").Trim();
        var checkbox = new CheckBox { Text = label, TooltipText = SettingDescription(label, text), Position = new Vector2(8, y), Size = new Vector2(390, 28), FocusMode = FocusModeEnum.None };
        StyleCheckBox(checkbox);
        checkbox.Toggled += _ => SettingsChanged(); parent.AddChild(checkbox); checkbox.Size = new Vector2(390, 28);
        AddSettingHelp(checkbox, label); return checkbox;
    }

    private void StyleCheckBox(CheckBox checkbox)
    {
        checkbox.AddThemeIconOverride("checked", checkedIcon); checkbox.AddThemeIconOverride("unchecked", uncheckedIcon);
        checkbox.AddThemeIconOverride("checked_disabled", checkedIcon); checkbox.AddThemeIconOverride("unchecked_disabled", uncheckedIcon);
        // 各状态使用相同内边距和图标尺寸，避免勾选时文字横移。
        var style = new StyleBoxFlat { BgColor = Colors.Transparent, ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 2, ContentMarginBottom = 2 };
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "focus", "disabled" }) checkbox.AddThemeStyleboxOverride(state, style);
    }

    private static Texture2D CheckIcon(bool selected)
    {
        using var image = new Image();
        var tick = selected ? "<path d='M4 8l3 3 5-6' fill='none' stroke='#e2d29e' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'/>" : "";
        image.LoadSvgFromString("<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16'><rect x='1' y='1' width='14' height='14' rx='2' fill='#171610' stroke='#9b8962'/>" + tick + "</svg>");
        return ImageTexture.CreateFromImage(image);
    }

    private CheckBox ProtectionRow(Control parent, string title, float y, out SpinBox percent)
    {
        var toggle = SettingToggle(parent, title, y); toggle.Size = new Vector2(140, 28);
        Text(parent, title == "自动喝蓝" ? "魔力≤" : "生命≤", 158, y, 50).Size = new Vector2(50, 28);
        percent = SettingPercent(parent, 213, y, 100); return toggle;
    }

    private SpinBox SettingPercent(Control parent, float x, float y, float width)
    {
        var percent = new SpinBox { Position = new Vector2(x, y), MinValue = 1, MaxValue = 95, Step = 1, Suffix = "%" };
        parent.AddChild(percent);
        percent.GetLineEdit().ThemeTypeVariation = "GamePercent";
        percent.Size = new Vector2(width, 28);
        percent.ValueChanged += _ => SettingsChanged(); return percent;
    }

    private void ToggleSettings() { if (settingsDialog.Visible) CloseSettings(); else OpenSettings(); }

    private void OpenSettings()
    {
        loadingSettings = true;
        soundEnabled.SetPressedNoSignal(preferences.SoundEnabled); volumeSlider.Value = preferences.Volume; RefreshVolume();
        movementMode.ButtonPressed = preferences.DefaultRun; healthBars.ButtonPressed = preferences.ShowHealthBars;
        playerNames.ButtonPressed = preferences.ShowPlayerNames;
        npcNames.ButtonPressed = preferences.ShowNpcNames; monsterNames.ButtonPressed = preferences.ShowMonsterNames; itemNames.ButtonPressed = preferences.ShowItemNames;
        crtFilter.ButtonPressed = preferences.CrtFilter;
        perspectiveStage.ButtonPressed = preferences.PerspectiveStage;
        objectVisualHeight.ButtonPressed = preferences.ObjectVisualHeight;
        contactShadows.ButtonPressed = preferences.ContactShadows;
        atmosphericPerspective.ButtonPressed = preferences.AtmosphericPerspective;
        depthOfField.ButtonPressed = preferences.DepthOfField;
        crtStrength.Select(preferences.CrtStrength - 1);
        crtCurvature.Select(preferences.CrtCurvature);
        autoHp.ButtonPressed = preferences.AutoHp; hpPercent.Value = preferences.HpPercent; autoMp.ButtonPressed = preferences.AutoMp; mpPercent.Value = preferences.MpPercent;
        autoRandom.ButtonPressed = preferences.AutoRandom; randomPercent.Value = preferences.RandomPercent; autoTown.ButtonPressed = preferences.AutoTown; townPercent.Value = preferences.TownPercent;
        noMonsterRandom.ButtonPressed = preferences.NoMonsterRandom; autoRoam.ButtonPressed = preferences.AutoRoam;
        autoRetaliate.SetPressedNoSignal(preferences.AutoRetaliate); attackPlayers.SetPressedNoSignal(preferences.AttackPlayers);
        skipOwnedMonsters.SetPressedNoSignal(preferences.SkipOwnedMonsters);
        offlineHosting.SetPressedNoSignal(State.OfflineHostingEnabled);
        autoPickup.SetPressedNoSignal(preferences.AutoPickup); autoSell.SetPressedNoSignal(preferences.AutoSell); autoEquip.SetPressedNoSignal(preferences.AutoEquip);
        recycleWeakerEquipment.SetPressedNoSignal(preferences.RecycleWeakerEquipment);
        recycleOtherClassEquipment.SetPressedNoSignal(preferences.RecycleOtherClassEquipment);
        recycleEquipmentQualityProtection.SetPressedNoSignal(preferences.RecycleEquipmentQualityProtection);
        recycleEquipmentQuality.Select((int)preferences.RecycleEquipmentProtectAboveQuality - (int)EquipmentGrade.Normal);
        RefreshEquipmentRecycleSettings();
        itemRuleDraft = new(preferences.ItemRules, StringComparer.OrdinalIgnoreCase); FillItemRuleRows();
        FillClassSettings();
        loadingSettings = false; settingsDialog.Show(); settingsDialog.MoveToFront();
    }

    private void SettingsChanged()
    {
        if (loadingSettings || settingsSaveTimer == null) return;
        SettingsNotice("正在自动保存…"); settingsSaveTimer.Start();
    }

    private void CloseSettings()
    {
        if (settingsSaveTimer != null && !settingsSaveTimer.IsStopped() && !SaveSettings()) return;
        ApplyVolume(preferences.Volume, preferences.SoundEnabled); settingsDialog.Hide();
    }

    private bool SaveSettings()
    {
        settingsSaveTimer.Stop();
        var next = new ClientPreferences { Volume = (int)volumeSlider.Value, SoundEnabled = soundEnabled.ButtonPressed,
            DefaultRun = movementMode.ButtonPressed, ShowHealthBars = healthBars.ButtonPressed,
            ShowPlayerNames = playerNames.ButtonPressed,
            InventoryDisplayOrder = preferences.InventoryDisplayOrder,
            ShowNpcNames = npcNames.ButtonPressed, ShowMonsterNames = monsterNames.ButtonPressed, ShowItemNames = itemNames.ButtonPressed, CrtFilter = crtFilter.ButtonPressed, CrtStrength = crtStrength.Selected + 1,
            CrtCurvature = crtCurvature.Selected,
            PerspectiveStage = perspectiveStage.ButtonPressed, ObjectVisualHeight = objectVisualHeight.ButtonPressed, ContactShadows = contactShadows.ButtonPressed, AtmosphericPerspective = atmosphericPerspective.ButtonPressed, DepthOfField = depthOfField.ButtonPressed,
            AutoHp = autoHp.ButtonPressed, HpPercent = (int)hpPercent.Value, AutoMp = autoMp.ButtonPressed, MpPercent = (int)mpPercent.Value,
            AutoRandom = autoRandom.ButtonPressed, RandomPercent = (int)randomPercent.Value, AutoTown = autoTown.ButtonPressed, TownPercent = (int)townPercent.Value,
            NoMonsterRandom = noMonsterRandom.ButtonPressed, AutoRoam = autoRoam.ButtonPressed,
            AutoRetaliate = autoRetaliate.ButtonPressed, AttackPlayers = attackPlayers.ButtonPressed, SkipOwnedMonsters = skipOwnedMonsters.ButtonPressed,
            AutoPickup = autoPickup.ButtonPressed, PickupWhitelist = preferences.PickupWhitelist, PickupNames = preferences.PickupNames,
            RecycleWeakerEquipment = recycleWeakerEquipment.ButtonPressed, RecycleOtherClassEquipment = recycleOtherClassEquipment.ButtonPressed,
            RecycleEquipmentQualityProtection = recycleEquipmentQualityProtection.ButtonPressed,
            RecycleEquipmentProtectAboveQuality = (EquipmentGrade)((int)EquipmentGrade.Normal + recycleEquipmentQuality.Selected),
            AutoEquip = autoEquip.ButtonPressed, AutoSell = autoSell.ButtonPressed, SellWhitelist = preferences.SellWhitelist, SellNames = preferences.SellNames,
            ItemRules = new(itemRuleDraft, StringComparer.OrdinalIgnoreCase) };
        ReadClassSettings(next);
        return PersistSettings(next);
    }

    private bool PersistSettings(ClientPreferences next)
    {
        if (settingsFile.Length == 0) { SettingsNotice("进入角色后才能保存角色设置。"); return false; }
        next.Normalize(); var temporary = settingsFile + "." + Guid.NewGuid() + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(settingsFile))!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(next)); File.Move(temporary, settingsFile, true);
            if (next.AutoHp && !preferences.AutoHp || next.AutoMp && !preferences.AutoMp || next.AutoRandom && !preferences.AutoRandom || next.AutoTown && !preferences.AutoTown) automation.Resume();
            if (next.RecycleWeakerEquipment != preferences.RecycleWeakerEquipment || next.RecycleOtherClassEquipment != preferences.RecycleOtherClassEquipment ||
                next.RecycleEquipmentQualityProtection != preferences.RecycleEquipmentQualityProtection ||
                next.RecycleEquipmentProtectAboveQuality != preferences.RecycleEquipmentProtectAboveQuality) recycleRejected.Clear();
            if (next.AutoEquip != preferences.AutoEquip) { CancelAutoEquip(false); autoEquipDismissed.Clear(); autoEquipHeroDismissed.Clear(); }
            preferences = next;
            if (settingsTabs.CurrentTab == 4 && skillEquipmentPending == 0) { skillPreparationPaused = false; classSkillsPaused = false; }
            ApplyPreferences(); SettingsNotice("已自动保存。"); return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { ApplyVolume(preferences.Volume, preferences.SoundEnabled); SettingsNotice("保存失败，更改尚未生效：" + error.Message); return false; }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private void ResetSettingsConfirmation()
    {
        if (!settingsSaveTimer.IsStopped() && !SaveSettings()) return;
        resetSettingsDialog.PopupCentered();
    }

    private void ResetSettings()
    {
        settingsSaveTimer.Stop();
        if (!PersistSettings(new ClientPreferences())) return;
        if (State.OfflineHostingEnabled) SendOfflineHosting(false);
        StopAutoBattle(); preparedSkill = null;
        OpenSettings(); SettingsNotice("已恢复默认设置并保存。");
    }

    private void SettingsNotice(string text) { settingsHint.Text = text; settingsHint.TooltipText = text; }

    private void ApplyPreferences()
    {
        preferences.SetItemCatalog(Assets.ItemCatalog);
        if (actionTarget != 0 && !autoBattleEnabled) running = preferences.DefaultRun;
        ApplyVolume(preferences.Volume, preferences.SoundEnabled);
        World.ShowHealthBars = preferences.ShowHealthBars;
        World.ShowPlayerNames = preferences.ShowPlayerNames;
        RequestHealthDisplay();
        UpdateAutomaticCombatSubscription();
        World.ShowNpcNames = preferences.ShowNpcNames; World.ShowMonsterNames = preferences.ShowMonsterNames; World.ShowItemNames = preferences.ShowItemNames; World.ItemPreferences = preferences;
        crtOverlay.Visible = preferences.CrtFilter;
        crtScreenCopy.Visible = preferences.CrtFilter;
        World.CrtCurvature = preferences.CrtFilter ? preferences.CrtCurvature : 0;
        World.PerspectiveStage = preferences.PerspectiveStage;
        World.ObjectVisualHeight = preferences.ObjectVisualHeight;
        World.ContactShadows = preferences.ContactShadows;
        World.AtmosphericPerspective = preferences.AtmosphericPerspective;
        World.DepthOfField = preferences.DepthOfField;
        ((ShaderMaterial)crtOverlay.Material).SetShaderParameter("strength", preferences.CrtStrength);
        ((ShaderMaterial)crtOverlay.Material).SetShaderParameter("curvature", preferences.CrtCurvature);
    }

    private void RefreshVolume()
    {
        var enabled = soundEnabled.ButtonPressed;
        volumeSlider.Editable = enabled; volumeValue.Text = !enabled || volumeSlider.Value == 0 ? "静音" : $"{volumeSlider.Value:0}%";
        ApplyVolume((int)volumeSlider.Value, enabled);
    }

    private void ApplyVolume(int volume, bool enabled)
    {
        AudioServer.SetBusMute(AudioServer.GetBusIndex("Master"), !enabled || volume == 0);
        var db = volume == 0 ? -80 : Mathf.LinearToDb(volume / 100f);
        music.VolumeDb = -18 + db;
        foreach (var player in effectPlayers) player.VolumeDb = -3 + db;
    }
}
