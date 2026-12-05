using Crystal.Native;
using Godot;

public partial class Main
{
    private string ItemText(UserItem item) => string.Join('\n', new[] { ItemPresentation.Name(item) }
        .Append(ItemPresentation.Category(item)).Concat(ItemPresentation.Stats(item)).Concat(ItemPresentation.Requirements(item, State, HeroInventoryContext).Select(requirement => requirement.Text))
        .Append(ItemPresentation.Details(item)).Append(item.Info == null ? "" : ItemDescriptions.Text(item.Info)));

    private void ItemTooltip(Button button, UserItem? item, string empty = "空格")
    {
        button.TooltipText = item == null ? empty : ItemText(item);
        if (button is ItemTipButton rich) { rich.Item = item; rich.TooltipBuilder = item == null ? null : () => BuildItemTooltip(item); rich.QueueRedraw(); }
    }

    internal Control BuildItemTooltip(UserItem item)
    {
        var scroll = new ItemTooltip { Name = "ItemTooltipScroll", Theme = Theme };
        var columns = new HBoxContainer { Name = "ItemComparison" }; columns.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(columns);
        void Populate()
        {
            foreach (var child in columns.GetChildren()) { columns.RemoveChild(child); child.QueueFree(); }
            AddItemTooltipColumn(columns, item, "物品详情");
            if (item.Info == null || State.User == null || SubjectEquipment.Any(worn => worn?.UniqueID == item.UniqueID)) return;
            foreach (var slot in ItemPresentation.Slots(item.Info.Type))
                if (SubjectEquipment.ElementAtOrDefault(slot) is { } worn && worn.Info != null)
                {
                    AddItemTooltipColumn(columns, worn, $"已装备 · {((EquipmentSlot)slot).ToLocalizedString()}", item);
                }
        }
        scroll.ContentRevision = () => HashCode.Combine(State.ItemOwnerNameRevision, State.InventoryRevision, HeroInventoryContext); scroll.RefreshContent = Populate;
        Populate();
        return scroll;
    }

    private void AddItemTooltipColumn(Control parent, UserItem item, string title, UserItem? candidate = null)
    {
        if (HandshakeReady && Connection.Connected && State.RequestItemOwnerName(item.SoulBoundId))
            Send(new ClientPackets.RequestUserName { UserID = (uint)item.SoulBoundId });
        var card = new PanelContainer { Name = "ItemTooltipCard", SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
        card.AddThemeStyleboxOverride("panel", GetThemeStylebox("panel", "GameItemTooltip")); parent.AddChild(card);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(200, 0) }; card.AddChild(column);
        RichTextLabel MakeText(Control target, string name)
        {
            var label = new RichTextLabel { Name = name, FitContent = true, ScrollActive = false,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("normal_font_size", name == "ItemTooltipTitle" ? 12 : 11); target.AddChild(label); return label;
        }
        var text = MakeText(column, "ItemTooltipTitle");
        void Line(string value, Color? tint = null) { text.PushColor(tint ?? Colors.White); text.AddText(value + "\n"); text.Pop(); }
        var qualityColour = EquipmentAppraisal.Colour(item);
        var colour = new Color(qualityColour.R / 255f, qualityColour.G / 255f, qualityColour.B / 255f);
        var sectionColour = new Color("78d8df");
        text.PushBold(); Line(ItemPresentation.Name(item), colour); text.Pop();
        if (item.Info != null && candidate == null)
        {
            var description = new Label { Name = "ItemTooltipBrief", Text = ItemDescriptions.Brief(item.Info),
                ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            description.AddThemeFontSizeOverride("font_size", ClientUi.Small);
            description.AddThemeColorOverride("font_color", new Color("b8b0a2")); column.AddChild(description);
        }
        if (candidate != null || EquipmentAppraisal.Pending(item)) text = MakeText(column, "ItemTooltipContext");
        if (candidate != null) { text.PushFontSize(10); Line(title, new Color("b8b0a2")); text.Pop(); }
        if (EquipmentAppraisal.Pending(item)) Line("未鉴定", new Color("b8b0a2"));
        column.AddChild(new ItemTooltipSeparator());
        var summary = new HBoxContainer { Name = "ItemTooltipSummary", CustomMinimumSize = new Vector2(0, 44) };
        summary.AddThemeConstantOverride("separation", 12); column.AddChild(summary);
        if (item.Info != null)
        {
            var frame = new PanelContainer { Name = "ItemTooltipIconFrame", CustomMinimumSize = new Vector2(40, 40),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            frame.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color("303136"), BorderColor = new Color("b7b7ae"),
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                ContentMarginLeft = 1, ContentMarginRight = 1, ContentMarginTop = 1, ContentMarginBottom = 1,
                CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2, CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2, AntiAliasing = false });
            summary.AddChild(frame);
            var inset = new PanelContainer { Name = "ItemTooltipIconInset", MouseFilter = MouseFilterEnum.Ignore };
            inset.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color("25262b"), BorderColor = new Color("101113"),
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                ContentMarginLeft = 3, ContentMarginRight = 3, ContentMarginTop = 3, ContentMarginBottom = 3 });
            frame.AddChild(inset);
            var image = new ItemIconRect { Assets = Assets, Info = item.Info, Texture = Assets.ItemIcon(item.Info),
                MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Nearest };
            inset.AddChild(image);
            image.Name = "ItemTooltipImage"; image.CustomMinimumSize = new Vector2(32, 32);
            image.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize; image.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
            image.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        }
        text = MakeText(summary, "ItemTooltipMetadata"); text.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        if (item.Info != null)
            foreach (var detail in ItemPresentation.Details(item).Split(" · ").OrderBy(detail => detail.StartsWith("耐久")))
            {
                var split = detail.IndexOf(' ');
                Line(split < 0 ? detail : detail[..split] + "：" + detail[(split + 1)..],
                    detail.StartsWith("耐久") ? new Color(ClientDurability.Colour(item)) : null);
            }
        if (item.Info?.IsEquipment == true && State.User != null && item.Info.Type is not (ItemType.Torch or ItemType.Mount))
        {
            var role = HeroInventoryContext && State.Hero != null ? State.Hero.Class : State.User.Class;
            Line($"{role.ToLocalizedString()}评分：{EquipmentScoring.Value(item, role):0.##}", new Color("b8b0a2"));
        }
        var statLines = ItemPresentation.StatLines(item).Where(line => line.Length == 0 || line[0].Text != "特殊效果：").ToArray();
        if (statLines.Length > 0)
        {
            column.AddChild(new ItemTooltipSeparator());
            text = MakeText(column, candidate == null ? "ItemDetails" : "EquippedComparison");
            Line("[基础属性]：", sectionColour);
        }
        foreach (var line in statLines)
        {
            foreach (var part in line)
            {
                text.PushColor(part.Quality ? colour : Colors.White); text.AddText(part.Text); text.Pop();
            }
            text.AddText("\n");
        }
        var petType = item.Info?.Type == ItemType.Pets ? (IntelligentCreatureType)item.Info.Shape : IntelligentCreatureType.None;
        var companionLevel = PetCompanions.IsPet(petType) ? PetCompanions.Level(petType) : PetCompanions.MountLevel(item.Info);
        if (companionLevel > 0)
        {
            column.AddChild(new ItemTooltipSeparator()); text = MakeText(column, "CompanionProperties");
            Line("[随行属性]：", sectionColour);
            if (PetCompanions.IsPet(petType))
            {
                Line($"生命 +{companionLevel * 10}　魔力 +{companionLevel * 5}");
                Line($"自动拾取间隔 {PetCompanions.PickupMilliseconds(petType) / 1000.0:0.##}秒");
            }
            var recovery = PetCompanions.RecoveryPerSecond(companionLevel);
            Line($"每秒恢复生命 {recovery}　魔力 {recovery}");
            if (!PetCompanions.IsPet(petType)) Line("自带鞍具与战铃，可骑乘作战");
            Line("装备后生效", new Color("b8b0a2"));
        }
        if (EquipmentAppraisal.SpecialText(item) is { Length: > 0 } special)
        {
            column.AddChild(new ItemTooltipSeparator()); text = MakeText(column, "ItemSpecialProperties");
            Line("[特殊属性]：", new Color("78d888")); Line(special, new Color("78d888"));
        }
        var requirements = ItemPresentation.Requirements(item, State, HeroInventoryContext).ToArray();
        if (requirements.Length > 0)
        {
            column.AddChild(new ItemTooltipSeparator()); text = MakeText(column, "ItemRequirements");
            Line("[使用要求]：", sectionColour);
            foreach (var requirement in requirements) Line(requirement.Text, requirement.Met ? null : new Color("ff6060"));
        }
        var fullDescription = item.Info == null ? "" : ItemDescriptions.Text(item.Info);
        if (candidate == null && (fullDescription.Trim().Contains('\n') || fullDescription.Trim().Length > 20))
        {
            column.AddChild(new ItemTooltipSeparator()); text = MakeText(column, "ItemDescription");
            Line("[物品说明]：", sectionColour); Line(fullDescription);
        }
        var setLines = EquipmentSetPresentation.Lines(item, State.EquipmentSets, SubjectEquipment, State.Items).ToArray();
        if (setLines.Length > 0)
        {
            column.AddChild(new ItemTooltipSeparator());
            text = new RichTextLabel { Name = "EquipmentSetDetails", FitContent = true, ScrollActive = false, MouseFilter = MouseFilterEnum.Ignore,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(230, 0) };
            text.AddThemeFontSizeOverride("normal_font_size", 11); column.AddChild(text);
            Line("[套装属性]：", sectionColour);
            foreach (var line in setLines) Line(line.Text, line.Active ? new Color("78d888") : new Color("a0a0a0"));
        }
        if (candidate != null)
        {
            column.AddChild(new ItemTooltipSeparator());
            text = new RichTextLabel { Name = "ComparisonDifference", FitContent = true, ScrollActive = false, MouseFilter = MouseFilterEnum.Ignore };
            text.AddThemeFontSizeOverride("normal_font_size", 11); column.AddChild(text);
            Line("[属性对比]：", sectionColour);
            foreach (var line in ItemPresentation.ComparisonLines(candidate, item))
            {
                foreach (var part in line)
                {
                    text.PushColor(part.Change > 0 ? new Color("78d888") : part.Change < 0 ? new Color("ff6060") : Colors.White);
                    text.AddText(part.Text); text.Pop();
                }
                text.AddText("\n");
            }
        }
    }
}
