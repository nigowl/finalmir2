using Godot;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyItemPresentation()
    {
        stage = "item service footer, quality and anchored illustrated tooltips";
        var before = ServiceAssets();
        if (OS.GetCmdlineUserArgs().Contains("--verify-selection-style")) { await VerifySelectionStyles(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-recycle-hero-equipment")) { await VerifyRecycleAndHeroEquipment(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-character-settings")) { await VerifyCharacterSettingsAndAutoEquip(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-gold-frames")) { await VerifyGoldFrames(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-ui-polish")) { await VerifyUiPolish(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-game-interactions")) { await VerifyGameInteractions(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-automatic-combat")) { await VerifyAutomaticCombat(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-item-rule-columns")) { await VerifyItemRuleColumns(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-equipment-slots")) { await VerifyEquipmentSlots(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-equipment-recycle-settings")) { await VerifyEquipmentRecycleSettings(); return; }
        GameArt("关闭背包").GetParent<Control>().Show();
        if (OS.GetCmdlineUserArgs().Contains("--verify-presentation-comparison-only"))
        {
            var original = State.User!.Equipment[0];
            try { State.User.Equipment[0] = State.User.Inventory[8]; await CheckTip((ItemTipButton)await VisibleBagCell(34), "item-presentation-independent-comparison"); }
            finally { State.User.Equipment[0] = original; }
            GD.Print("PASS native independent comparison: two separate detail cards, name headers, left icons with right metadata, full text widths, slow gap crossing, hover retention, fixed position and fade in/out."); return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--verify-presentation-icon-only"))
        { await CheckTip((ItemTipButton)await VisibleBagCell(34), "item-presentation-icon-left"); GD.Print("PASS native item icon: name header, left image and right weight/durability, grouped full-width details, fixed placement and fade in/out."); return; }
        if (OS.GetCmdlineUserArgs().Contains("--verify-presentation-quality-only"))
        { await VerifyQualityCells(); GD.Print("PASS native quality: 30-percent whole-cell tints, synchronized glowing border, animated brightness and hidden grade protection."); return; }
        if (!OS.GetCmdlineUserArgs().Contains("--verify-presentation-tooltips-only"))
        { await VerifyServiceButtonLayout(); await VerifyQualityCells(); }
        await VisibleBagCell(34);
        var shortcut = WindowField<System.Collections.Generic.List<(Button button, int slot)>>("inventorySlots").First(pair => pair.slot == 0).button as ItemTipButton
            ?? throw new Exception("缺少快捷栏格。");
        await CheckTip(shortcut, "item-presentation-shortcut");
        await CheckTip((ItemTipButton)await VisibleBagCell(34), "item-presentation-equipment");
        var worn = State.User!.Equipment[0];
        try
        {
            State.User.Equipment[0] = State.User.Inventory[8];
            await CheckTip((ItemTipButton)await VisibleBagCell(34), "item-presentation-independent-comparison");
        }
        finally { State.User.Equipment[0] = worn; }
        var size = GetWindow().Size; GetWindow().Size = new Vector2I(1280, 960);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await CheckTip(shortcut, "item-presentation-shortcut-resized"); GetWindow().Size = size;
        var sample = State.User!.Inventory[34].Clone(); await VerifyItemTooltipScroll(sample);
        if (ServiceAssets() != before) throw new Exception("展示检查改变了真实资产。");
        if (!OS.GetCmdlineUserArgs().Contains("--verify-presentation-layout")) await VerifyAutomaticDrop(true);
        File.WriteAllText(Argument("--services-record"), ServiceAssets());
        GD.Print("PASS native item presentation: aligned appraisal/repair/refine footer, subtle whole-cell quality tint and pulsing border increasing by grade without hidden grade disclosure, item images, nearby shortcut/bag tooltips, bounded actual wheel and unchanged assets.");
    }

    private async Task VerifyServiceButtonLayout()
    {
        await OpenServiceNpc("装备鉴定");
        var panel = WindowField<Control>("repairPanel"); var all = WindowField<Button>("itemServiceAll"); var confirm = WindowField<Button>("repairConfirm");
        var cell = WindowField<Button>("repairCell"); var refresh = WindowField<Button>("itemServiceRefresh");
        if (all.Size != new Vector2(142, 26) || confirm.Size != all.Size || all.Position.Y != panel.Size.Y - 30 || confirm.Position.Y != all.Position.Y ||
            confirm.Position.X - all.GetRect().End.X != 8 || refresh.Position.X != cell.Position.X || refresh.Size.X != cell.Size.X)
            throw new Exception($"物品服务按钮未对齐底栏/拖入格：{all.GetRect()} / {confirm.GetRect()} / {refresh.GetRect()}。");
        await MoveMouse(new Vector2(680, 400)); await Screenshot("item-presentation-appraisal");
        await OpenServiceNpc("普通修理");
        if (all.Visible || confirm.Position.Y != panel.Size.Y - 30) throw new Exception("单个物品服务底栏错误。");
        await Screenshot("item-presentation-repair");
        await OpenServiceNpc("装备升级");
        if (confirm.Position.Y != panel.Size.Y - 30) throw new Exception("加高升级窗口没有同步底栏按钮。");
        WindowCall("CloseItemService");
    }

    private async Task VerifyQualityCells()
    {
        var bag = await VisibleBagCell(30); await MoveMouse(new Vector2(500, 380)); await Screenshot("item-presentation-quality");
        using (var pixels = GetViewport().GetTexture().GetImage())
        {
            Color Sample(int slot)
            {
                var at = Client.FindChild($"InventorySlot{slot}", true, false) as Control ?? throw new Exception("缺少品质样本格。");
                var point = GetViewport().GetFinalTransform() * (at.GetGlobalRect().Position + new Vector2(10, 12));
                return pixels.GetPixel((int)point.X, (int)point.Y);
            }
            var ordinary = Sample(30); var hidden = Sample(35);
            if (Math.Abs(ordinary.R - hidden.R) + Math.Abs(ordinary.G - hidden.G) + Math.Abs(ordinary.B - hidden.B) > .03f)
                throw new Exception("未鉴定格子的底色泄露隐藏品质。");
            for (var slot = 31; slot <= 34; slot++)
            {
                var actual = Sample(slot); var quality = EquipmentAppraisal.Colour(State.User!.Inventory[slot]);
                var channels = new[] { quality.R / 255f, quality.G / 255f, quality.B / 255f };
                var channel = Array.IndexOf(channels, channels.Max());
                var alpha = (actual[channel] - ordinary[channel]) / (channels[channel] - ordinary[channel]);
                if (alpha is < .22f or > .32f) throw new Exception("品质背景不是约30%的同色半透明覆盖。");
            }
        }
        var supreme = (Control)Client.FindChild("InventorySlot34", true, false);
        var area = GetViewport().GetFinalTransform() * supreme.GetGlobalRect();
        using (var first = GetViewport().GetTexture().GetImage())
        {
            await ToSignal(GetTree().CreateTimer(.2), SceneTreeTimer.SignalName.Timeout);
            using var second = GetViewport().GetTexture().GetImage(); var changed = 0;
            for (var y = (int)area.Position.Y + 5; y < (int)area.End.Y - 5; y++)
                for (var x = (int)area.Position.X + 5; x < (int)area.End.X - 5; x++)
                    if (first.GetPixel(x, y) != second.GetPixel(x, y)) changed++;
            if (changed < 10) throw new Exception("品质背景没有同步闪烁。");
            changed = 0;
            for (var x = (int)area.Position.X + 4; x < (int)area.End.X - 4; x++)
                if (first.GetPixel(x, (int)area.Position.Y + 2) != second.GetPixel(x, (int)area.Position.Y + 2)) changed++;
            if (changed < 10) throw new Exception("极品边框没有发光闪烁。");
        }
        foreach (var slot in new[] { 31, 32, 33, 34, 35 })
        {
            var button = (ItemTipButton)await VisibleBagCell(slot);
            if (!button.ShowQualityTint || button.Item?.Identified != (slot != 35) || slot == 35 && EquipmentAppraisal.Name(button.Item) != "未鉴定")
                throw new Exception("背包品质强调或未鉴定隐藏错误。");
        }
    }

    private async Task VerifyAutomaticDrop(bool automatic)
    {
        stage = automatic ? "real monster automatic appraisal" : "real monster hidden appraisal after disabling";
        WindowCall("CloseItemService");
        var original = State.User!.Inventory.Where(item => item != null).Select(item => item.UniqueID).ToHashSet();
        var pending = State.User.Inventory.Where(EquipmentAppraisal.Pending).Select(item => item.UniqueID).ToArray();
        var monster = State.Actors.Values.Single(actor => actor.Kind == ObjectType.Monster && actor.Name == "掉落试炼兽" && !actor.Dead);
        Client.SelectTarget(monster.Id); await Until(() => monster.Dead);
        await Until(() => State.Actors.Values.Any(actor => actor.Kind == ObjectType.Item && actor.Name == "光效试炼剑"));
        Client.SelectTarget(State.Actors.Values.First(actor => actor.Kind == ObjectType.Item && actor.Name == "光效试炼剑").Id);
        await Until(() => State.User.Inventory.Any(item => item != null && !original.Contains(item.UniqueID)));
        var gained = State.User.Inventory.Single(item => item != null && !original.Contains(item.UniqueID));
        if (gained.Identified != automatic || !gained.AddedStats.Equals(automatic ? EquipmentAppraisal.Bonuses(gained) : new Stats()) ||
            pending.Any(id => !EquipmentAppraisal.Pending(State.User.Inventory.Single(item => item?.UniqueID == id))))
            throw new Exception("原怪物实际掉落鉴定状态、一次性加成或旧未鉴定装备保护错误。");
        File.WriteAllText(Argument("--services-record"), ServiceAssets());
        GD.Print($"PASS native automatic appraisal={automatic}: original TCP kill/drop/pickup, actual quality/stats, old pending equipment retained.");
    }

    private static string TooltipContent(Node root) => string.Join('\n', root.FindChildren("*", "RichTextLabel", true, false).OfType<RichTextLabel>().Select(label => label.GetParsedText()));

    private async Task CheckTip(ItemTipButton source, string shot)
    {
        stage = shot;
        if (!source.IsVisibleInTree()) throw new Exception("悬停目标物品格未显示。");
        GetWindow().GrabFocus();
        await MoveMouse(new Vector2(100, 100)); await MoveMouse(source.GetGlobalRect().GetCenter());
        await Until(() => GodotObject.IsInstanceValid(source.OpenTooltip) && source.OpenTooltip!.Modulate.A > 0);
        var tooltip = source.OpenTooltip!; var fixedPosition = tooltip.Position; var last = tooltip.Modulate.A;
        if (last >= 1) throw new Exception("详情未淡入。");
        while (tooltip.Modulate.A < .99f)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (tooltip.Position != fixedPosition || tooltip.Modulate.A < last) throw new Exception("淡入时详情发生滑动。");
            last = tooltip.Modulate.A;
        }
        await Until(() => tooltip.FindChildren("ItemTooltipImage", "TextureRect", true, false).OfType<TextureRect>().Any(image => image.Texture != null));
        if (tooltip.FindChild("ItemComparison", true, false) is not HBoxContainer sections) throw new Exception("详情卡片没有并排排列。");
        var cards = sections.GetChildren().OfType<PanelContainer>().ToArray();
        if (cards.Length == 0 || shot.Contains("independent-comparison") && cards.Length != 2 || cards.Any(card => card.GetThemeStylebox("panel") is not StyleBoxFlat { BorderWidthLeft: 1, ContentMarginLeft: 8 })) throw new Exception("详情没有独立背景。");
        foreach (var card in cards)
        {
            var icon = card.FindChildren("ItemTooltipImage", "TextureRect", true, false).OfType<TextureRect>().First();
            var frame = (PanelContainer)card.FindChild("ItemTooltipIconFrame", true, false);
            var inset = (PanelContainer)card.FindChild("ItemTooltipIconInset", true, false);
            var title = (RichTextLabel)card.FindChild("ItemTooltipTitle", true, false);
            var brief = card.FindChild("ItemTooltipBrief", true, false) as Label;
            if (card == cards[0] && (brief == null || brief.GetThemeFontSize("font_size") != ClientUi.Small || string.IsNullOrWhiteSpace(brief.Text) || brief.Text.Contains('\n') ||
                brief.GlobalPosition.Y < title.GetGlobalRect().End.Y || !brief.ClipText || brief.TextOverrunBehavior != TextServer.OverrunBehavior.TrimEllipsis))
                throw new Exception("物品详情缺少名称下方的小号单行简介。");
            if (card != cards[0] && (brief != null || card.FindChild("ItemDescription", true, false) != null))
                throw new Exception("右侧已装备对比不应显示装备简介或物品说明。");
            if (frame.Size != new Vector2(40, 40) || icon.Size != new Vector2(32, 32) ||
                frame.GetThemeStylebox("panel") is not StyleBoxFlat { BorderWidthLeft: 1, ContentMarginLeft: 1 } ||
                inset.GetThemeStylebox("panel") is not StyleBoxFlat { BorderWidthLeft: 1, ContentMarginLeft: 3 } ||
                icon.GlobalPosition - frame.GlobalPosition != new Vector2(4, 4) || title.GetThemeFontSize("normal_font_size") != 12)
                throw new Exception("图标没有40px深灰双层细框、4px留白或名称未突出显示。");
            var summary = (Control)card.FindChild("ItemTooltipSummary", true, false);
            var metadata = (RichTextLabel)card.FindChild("ItemTooltipMetadata", true, false);
            if (title.GetGlobalRect().End.Y > summary.GlobalPosition.Y || frame.GetGlobalRect().End.X + 10 > metadata.GlobalPosition.X ||
                Math.Abs(frame.GlobalPosition.X - title.GlobalPosition.X) > 1 || title.Size.X < 195 ||
                !(metadata.GetParsedText().Contains("重量：") || metadata.GetParsedText().Contains("单重：")) || title.GetParsedText().Length == 0)
                throw new Exception("详情未按名称、左图标右重量耐久排列，或正文宽度被压缩。");
            foreach (var name in new[] { "ItemDetails", "EquippedComparison", "ItemSpecialProperties", "ItemRequirements", "ItemDescription" })
                if (card.FindChild(name, true, false) is RichTextLabel group &&
                    (group.GlobalPosition.Y < summary.GetGlobalRect().End.Y || group.Size.X < title.Size.X - 1 || string.IsNullOrWhiteSpace(group.GetParsedText())))
                    throw new Exception("属性分组未全宽排列、顺序错误或出现空分组。");
        }
        var tip = tooltip.GetGlobalRect(); var rect = source.GetGlobalRect();
        if (!source.GetViewport().GetVisibleRect().Encloses(tip) || tip.Intersects(rect)) throw new Exception("详情越界或遮挡物品格。");
        var bridge = tip.End.Y <= rect.Position.Y ? new Vector2(rect.GetCenter().X, (tip.End.Y + rect.Position.Y) / 2) :
            tip.End.X <= rect.Position.X ? new Vector2((tip.End.X + rect.Position.X) / 2, rect.GetCenter().Y) :
            new Vector2((rect.End.X + tip.Position.X) / 2, rect.GetCenter().Y);
        await MoveMouse(bridge); await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
        if (!GodotObject.IsInstanceValid(tooltip) || tooltip.Modulate.A < .99f) throw new Exception("鼠标跨过物品与详情的间隔时详情消失。");
        await MoveMouse(tip.Position + new Vector2(18, 18));
        await ToSignal(GetTree().CreateTimer(.3), SceneTreeTimer.SignalName.Timeout);
        if (!GodotObject.IsInstanceValid(tooltip) || tooltip.Modulate.A < .99f || tooltip.Position != fixedPosition || source.IsHovered()) throw new Exception("鼠标移入详情后消失或发生滑动。");
        State.InventoryRevision++;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!GodotObject.IsInstanceValid(tooltip) || tooltip.Modulate.A < .99f || tooltip.Position != fixedPosition)
            throw new Exception("角色战斗或移动期间的物品状态更新导致悬浮详情闪烁。");
        if (Argument("--screenshot") is { Length: > 0 } path) Capture(Path.ChangeExtension(path, shot + ".png"));
        await MoveMouse(new Vector2(80, 80));
        await Until(() => !GodotObject.IsInstanceValid(tooltip) || tooltip.Modulate.A < .99f);
        if (!GodotObject.IsInstanceValid(tooltip)) throw new Exception("详情没有淡出过程。");
        await Until(() => !GodotObject.IsInstanceValid(tooltip));
    }
}
