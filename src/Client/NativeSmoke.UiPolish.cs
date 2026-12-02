using Godot;
using System.Text.Json;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyUiPolish()
    {
        var original = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(WindowField<ClientPreferences>("preferences")))!;
        var options = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(original))!;
        options.AutoSell = options.AutoPickup = options.AutoRoam = options.NoMonsterRandom = options.SmartBattle = false;
        options.CrtFilter = false;
        options.AutoHp = options.AutoMp = options.AutoRandom = options.AutoTown = options.AttackPlayers = options.AutoRetaliate = options.SkipOwnedMonsters = false;
        WindowCall("PersistSettings", options);
        try
        {
            var before = ServiceAssets();
            await VerifyPolishedWindows();
            if (ServiceAssets() != before) throw new Exception("界面查看、物品规则或NPC查询改变了资产。");
            await VerifyBattleWithWindows();
            File.WriteAllText(Argument("--services-record"), ServiceAssets());
            GD.Print("PASS native UI polish: compact material cells/context rules, actual current-map NPC query, page tabs, simple shadowed overlays and original combat across open windows.");
        }
        finally
        {
            WindowCall("StopAutoBattle"); ClosePolishWindows();
            WindowField<Godot.Timer>("settingsSaveTimer").Stop(); WindowCall("PersistSettings", original);
        }
    }

    private void ClosePolishWindows()
    {
        foreach (var name in new[] { "CloseEquipment", "CloseQuests", "CloseSocial", "CloseGroup", "CloseStorage", "ClosePublicShop", "CloseItemService", "CloseGuild", "CloseSettings" }) WindowCall(name);
        foreach (var name in new[] { "inventory", "questBag", "npc", "gameMenu", "tradeMenu", "npcInput", "dropDialog", "itemContext" }) WindowField<GodotObject>(name).Set("visible", false);
        Client.MiniMap.SetExpanded(false);
    }

    private async Task VerifyPolishedWindows()
    {
        stage = "pixel backgrounds, tabs, material bag and context rules";
        ClosePolishWindows();
        await VerifyWindowSkinPixels();
        if (Argument("--screenshot") is { Length: > 0 } output)
        {
            var source = Client.Assets.Sprite("Title", 196)!;
            using var raw = source.Texture.GetImage(); raw.SavePng(Path.ChangeExtension(output, "skin-raw-bag.png"));
            using var normal = OriginalArt.InventorySkin(source).GetImage(); normal.SavePng(Path.ChangeExtension(output, "skin-normal-bag.png"));
            using var materialSkin = OriginalArt.MaterialInventorySkin(source).GetImage(); materialSkin.SavePng(Path.ChangeExtension(output, "skin-material-bag.png"));
            GD.Print($"UI skin geometry: bag={raw.GetSize()}/{raw.GetUsedRect()}, normal={normal.GetSize()}, material={materialSkin.GetSize()}");
            foreach (var (library, index) in new[] { ("Title", 504), ("Title", 500), ("Prguse", 950), ("Prguse", 960), ("Prguse", 961), ("Prguse", 995), ("Prguse", 1) })
            {
                var sprite = Client.Assets.Sprite(library, index)!;
                using var pixels = sprite.Texture.GetImage();
                pixels.SavePng(Path.ChangeExtension(output, $"skin-{library}-{index}.png"));
                GD.Print($"UI native geometry: {library}/{index}={pixels.GetSize()}/{pixels.GetUsedRect()}");
            }
        }
        var bag = WindowField<Control>("inventory"); var materials = WindowField<Control>("questBag");
        bag.Show(); WindowCall("ToggleMaterialBag");
        var cells = WindowField<List<Button>>("questBagButtons");
        if (cells.Count != 40 || cells.Any(cell => cell is not OriginalItemButton || cell.Size != new Vector2(36, 32) ||
            cell.GetThemeStylebox("normal").ContentMarginLeft != ClientUi.SlotInset)) throw new Exception("材料栏未复用普通背包格子、尺寸和内边距。");
        await Screenshot("polish-bags");
        var material = State.User!.QuestInventory.First(item => item != null);
        await VerifyItemContext(cells[Array.IndexOf(State.User.QuestInventory, material)], material);
        materials.Hide();
        var item = State.User.Inventory.Skip(6).First(item => item != null && !EquipmentAppraisal.Pending(item));
        await VerifyItemContext(await VisibleBagCell(Array.IndexOf(State.User.Inventory, item)), item);
        bag.Hide();
        var outlines = (SelectionOutlineOverlay)Client.FindChild("ClientSelectionOutlines", true, false);
        for (var page = 0; page < 4; page++)
        {
            WindowCall("ShowEquipmentPage", page);
            var tabs = WindowField<List<OriginalButton>>("equipmentTabs");
            if (tabs.Any(outlines.HasDashedSelection) || tabs.Any(tab => tab.GetThemeStylebox("normal") is not StyleBoxEmpty || tab.GetThemeStylebox("pressed") is not StyleBoxEmpty))
                throw new Exception("人物页签仍有选中边框或选中/普通底图相同。");
            await Screenshot("polish-character-" + page);
        }
        WindowCall("CloseEquipment"); WindowCall("ToggleHeroWindow"); await Screenshot("polish-hero"); WindowCall("CloseEquipment");
        Client.OpenQuestJournal();
        var filters = WindowField<List<Button>>("questFilterButtons");
        await ClickSelectionControl(filters[2]);
        await Until(() => Client.FindChildren("AvailableQuestNpc", "Button", true, false).Any());
        if (!filters[2].ButtonPressed || !WindowField<bool>("availableNpcPage") || WindowField<int>("availableNpcMap") != State.Map!.MapIndex)
            throw new Exception("NPC页签没有独立选中或不是当前地图可接NPC。");
        await Screenshot("polish-quest-npcs");
        await ClickSelectionControl(filters[0]); await Screenshot("polish-quest-current");
        await ClickSelectionControl(filters[1]); await Screenshot("polish-quest-completed"); WindowCall("CloseQuests");
        await OpenCombinedShop("查看 商店");
        Button[] groups = [];
        await Until(() => (groups = Client.FindChildren("GoodsGroup", "Button", true, false).OfType<Button>().ToArray()).Length > 0);
        groups[0].ButtonPressed = true;
        if (groups.Any(outlines.HasDashedSelection) || Client.FindChildren("GoodsItem", "Button", true, false).OfType<Button>().Any(button => !button.HasMeta("no_selection_outline")))
            throw new Exception("商店商品仍绘制选中边框。");
        await Screenshot("polish-shop"); WindowField<Control>("npc").Hide();
        WindowCall("OpenSettings"); await Screenshot("polish-settings"); WindowCall("CloseSettings");
        VerifyGoldFrameStyles();
        foreach (var type in new[] { "GameOptionPopup", "PopupMenu" })
            if (Client.Theme.GetStylebox("panel", type) is not StyleBoxFlat { ShadowSize: > 0, BorderWidthLeft: 1, CornerRadiusTopLeft: 4 } style || style.ShadowColor.A > .15f || !FrameHasOpacity(style))
                throw new Exception(type + "没有保留简洁细边框和轻阴影。");
        WindowCall("ShowItemNotice", "获得：测试提示 · 仅本地显示", ChatType.System);
        await Screenshot("polish-minimap-notice");
        var prompt = new AcceptDialog { Title = "提示", DialogText = "普通提示信息与重要操作使用清晰的层次。", Size = new Vector2I(320, 130), Transient = true };
        Client.AddChild(prompt); prompt.PopupCentered(); await VerifyDialogSections(prompt, "polish-prompt"); prompt.Hide(); prompt.QueueFree();
        var drop = WindowField<ConfirmationDialog>("dropDialog");
        drop.DialogText = "丢弃测试物品？"; drop.PopupCentered(); await VerifyDialogSections(drop, "polish-drop-sections"); drop.Hide();
        Client.MiniMap.SetExpanded(true); await Screenshot("polish-map"); Client.MiniMap.SetExpanded(false);
        ClosePolishWindows();
    }

    private async Task VerifyDialogSections(AcceptDialog dialog, string screenshot)
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var sections = dialog.GetNode<FloatingDialogSections>("FloatingDialogSections");
        if (dialog.GetThemeFontSize("title_font_size") != ClientUi.Title + 1 || dialog.GetThemeStylebox("embedded_border") is not StyleBoxTexture style)
            throw new Exception("提示/确认标题未加大一号或未使用分区背景。");
        using (var texture = style.Texture.GetImage())
            if (texture.GetPixel(12, 12).A != 1 || texture.GetPixel(12, texture.GetHeight() - 12).A != 1 ||
                Math.Abs(texture.GetPixel(12, (int)style.TextureMarginTop).A - .8f) > .005f)
                throw new Exception("提示/确认窗没有保持头尾不透明、正文20%透明。");
        if (sections.MouseFilter != Control.MouseFilterEnum.Ignore || sections.FooterY <= 16 || sections.FooterY >= dialog.Size.Y - ClientUi.ButtonHeight)
            throw new Exception("提示或确认窗未按真实底部按钮分隔头部、内容和操作区。");
        await Screenshot(screenshot);
        using var pixels = GetViewport().GetTexture().GetImage();
        var scale = (Vector2)pixels.GetSize() / GetWindow().ContentScaleSize;
        foreach (var y in new[] { 0f, sections.Position.Y + sections.FooterY })
        {
            var point = (Vector2I)(((Vector2)dialog.Position + new Vector2(16, y)) * scale).Round();
            if (!Enumerable.Range(0, 3).Any(dy => { var colour = pixels.GetPixel(point.X, point.Y + dy); return Math.Abs(colour.R - 104 / 255f) < .02f && Math.Abs(colour.G - 88 / 255f) < .02f; }))
                throw new Exception("提示窗缺少实际分隔线像素：" + point);
        }
    }

    private async Task VerifyItemContext(Button cell, UserItem item)
    {
        var point = cell.GetGlobalRect().GetCenter(); await MoveMouse(point);
        using (var press = new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Right, Pressed = true }) GetViewport().PushInput(press, true);
        using (var release = new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Right }) GetViewport().PushInput(release, true);
        var menu = WindowField<PopupMenu>("itemContext"); await Until(() => menu.Visible);
        await Screenshot("polish-item-menu-" + item.UniqueID);
        foreach (var flag in new[] { ItemActions.Recycle, ItemActions.Pickup, ItemActions.Display })
        {
            var before = WindowField<ClientPreferences>("preferences").ForItem(item.Info);
            menu.EmitSignal(PopupMenu.SignalName.IdPressed, (long)flag);
            var saved = JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(WindowField<string>("settingsFile")))!;
            if (saved.ForItem(item.Info) != (before ^ flag)) throw new Exception("右键快捷规则没有按内部名称原子保存。");
            menu.EmitSignal(PopupMenu.SignalName.IdPressed, (long)flag);
        }
        menu.Hide();
    }

    private async Task VerifyBattleWithWindows()
    {
        stage = "real automatic combat reacquisition with every window open";
        var monster = State.Actors.Values.Single(actor => actor.Name == "归属试炼兽");
        var identity = JsonSerializer.Serialize(new { State.User!.Gold, Items = State.User.Inventory.Concat(State.User.QuestInventory).Concat(State.User.Equipment).Where(item => item != null)
            .OrderBy(item => item.UniqueID).Select(item => new { item.UniqueID, item.ItemIndex, item.Count, item.EquipmentQuality }) });
        var windows = new (string Name, Action Open, Action Close)[] {
            ("hero", () => WindowCall("ToggleHeroWindow"), () => WindowCall("CloseEquipment")),
            ("character", () => WindowCall("ShowEquipmentPage", 0), () => WindowCall("CloseEquipment")),
            ("attributes", () => WindowCall("ShowEquipmentPage", 1), () => WindowCall("CloseEquipment")),
            ("skills", () => WindowCall("ShowEquipmentPage", 3), () => WindowCall("CloseEquipment")),
            ("bag", () => WindowField<Control>("inventory").Show(), () => WindowField<Control>("inventory").Hide()),
            ("materials", () => WindowField<Control>("questBag").Show(), () => WindowField<Control>("questBag").Hide()),
            ("quests", () => Client.OpenQuestJournal(), () => WindowCall("CloseQuests")),
            ("settings", () => WindowCall("OpenSettings"), () => WindowCall("CloseSettings")),
            ("npc", () => WindowCall("RenderNpc", new List<string> { "查看对白时继续挂机。" }), () => WindowField<Control>("npc").Hide()),
            ("item-service", () => WindowCall("OpenItemService", PanelType.Recycle, 1f, false), () => WindowCall("CloseItemService")),
            ("public-shop", () => WindowField<Control>("publicShop").Show(), () => WindowCall("ClosePublicShop")),
            ("social", () => WindowCall("ToggleSocial", 0), () => WindowCall("CloseSocial")),
            ("group", () => Client.OpenGroup(), () => WindowCall("CloseGroup")),
            ("guild", () => Client.OpenGuild(), () => WindowCall("CloseGuild")),
            ("trade-view", () => WindowField<GodotObject>("tradeMenu").Set("visible", true), () => WindowField<GodotObject>("tradeMenu").Set("visible", false)),
            ("npc-input", () => WindowField<GodotObject>("npcInput").Set("visible", true), () => WindowField<GodotObject>("npcInput").Set("visible", false)),
            ("drop-confirmation", () => WindowField<ConfirmationDialog>("dropDialog").PopupCentered(), () => WindowField<ConfirmationDialog>("dropDialog").Hide()),
            ("game-menu", () => WindowField<PopupMenu>("gameMenu").PopupCentered(), () => WindowField<PopupMenu>("gameMenu").Hide()),
            ("map", () => Client.MiniMap.SetExpanded(true), () => Client.MiniMap.SetExpanded(false)),
            ("storage", () => WindowCall("OpenInventoryStorage"), () => WindowCall("CloseStorage"))
        };
        WindowCall("ToggleAutoBattle");
        foreach (var window in windows)
        {
            window.Open(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            SetWindowField("actionTarget", 0u); SetWindowField("nextBattleScan", 0L);
            var before = packets.Count;
            await Until(() => WindowField<bool>("autoBattleEnabled") && WindowField<uint>("actionTarget") == monster.Id &&
                packets.Skip(before).OfType<S.ObjectStruck>().Any(hit => hit.ObjectID == monster.Id && hit.AttackerID == State.User!.ObjectID) &&
                packets.Skip(before).OfType<S.DamageIndicator>().Any(hit => hit.ObjectID == monster.Id && hit.Damage < 0));
            if (window.Name == "hero") await Screenshot("polish-hero-auto-battle");
            GD.Print("PASS native open-window automatic combat: " + window.Name);
            window.Close();
        }
        WindowCall("StopAutoBattle");
        var after = JsonSerializer.Serialize(new { State.User.Gold, Items = State.User.Inventory.Concat(State.User.QuestInventory).Concat(State.User.Equipment).Where(item => item != null)
            .OrderBy(item => item.UniqueID).Select(item => new { item.UniqueID, item.ItemIndex, item.Count, item.EquipmentQuality }) });
        if (identity != after) throw new Exception("界面挂机检查改变物品身份、数量、品质或金币。");
    }
}
