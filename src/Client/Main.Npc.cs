using System.Text.RegularExpressions;
using System.Globalization;
using Godot;
using Crystal.Native;
using C = ClientPackets;
using S = ServerPackets;

public partial class Main
{
    private ScrollContainer npcScroll = null!;
    private Control repairPanel = null!;
    private Button repairCell = null!, repairConfirm = null!;
    private Label repairInfo = null!;
    private float repairRate;
    private ulong repairItem, pendingRepair;
    private int repairRevision = -1;
    private uint npcDialogueId;
    private bool npcCombinedBuy, npcCombinedSell;
    private Control? npcQuestSpacer;

    private void BuildNpc()
    {
        npc = Panel(game, 25, 45, 440, 225); npc.Name = "NpcDialog"; npc.Hide(); npc.ClipContents = true;
        WindowTitle(npc, "NPC对话 / 商店", 370);
        ArtButton(npc, "Prguse2", 360, 413, 3, "关闭 NPC", () => { npc.Hide(); shopMode = null; CloseNpcInput(); InvalidateNpcPurchase(); });
        npcScroll = new ScrollContainer { Name = "NpcScroll", Position = new Vector2(12, 33), Size = new Vector2(415, 156),
            ClipContents = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        npc.AddChild(npcScroll);
        var content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; content.AddThemeConstantOverride("separation", 3); npcScroll.AddChild(content);
        npcText = new VBoxContainer { Name = "NpcText", SizeFlagsHorizontal = SizeFlags.ExpandFill }; npcText.AddThemeConstantOverride("separation", 1); content.AddChild(npcText);
        npcGoods = new VBoxContainer { Name = "NpcGoods", SizeFlagsHorizontal = SizeFlags.ExpandFill }; npcGoods.AddThemeConstantOverride("separation", 0); content.AddChild(npcGoods);
        BuildItemServices();
        BuildNpcTransactions(); BuildNpcInput(); BuildMarket();
    }

    private void RenderNpc(List<string> page)
    {
        var openingConsign = marketConsignAfterOpen;
        RememberMarketLink(page); CloseMarket(); marketConsignAfterOpen = openingConsign;
        if (RenderAppraisalService(page)) return;
        CloseItemService();
        Clear(npcText); ClearNpcGoods(); shopMode = null; InvalidateNpcPurchase(); repairItem = 0;
        var lines = NpcDialoguePresentation.Normalize(page);
        var hasQuest = State.QuestsAt(npcDialogueId).Any();
        npcScroll.ScrollVertical = 0; npc.Visible = page.Count > 0 && (lines.Count > 0 || hasQuest);
        foreach (var line in lines)
        {
            var links = NpcDialoguePresentation.Links.Matches(line);
            if (line.Length == 0) { npcText.AddChild(NpcSpacer()); continue; }
            if (links.Count == 0) { npcText.AddChild(NpcWords(line)); continue; }
            var row = new HFlowContainer { Name = "NpcDialogueRow", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("h_separation", 5); row.AddThemeConstantOverride("v_separation", 0); npcText.AddChild(row);
            var offset = 0;
            void Words(string value)
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                var label = NpcWords(value.Trim());
                var width = npcText.GetThemeDefaultFont().GetStringSize(NpcDialoguePresentation.PlainText(value.Trim()), fontSize: ClientUi.Body).X;
                label.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                label.CustomMinimumSize = new Vector2(Math.Min(390, width + 1), 17); row.AddChild(label);
            }
            foreach (Match link in links)
            {
                Words(line[offset..link.Index]);
                var key = "[@" + link.Groups[2].Value.Split('/')[0] + "]";
                var caption = NpcDialoguePresentation.PlainText(link.Groups[1].Value);
                row.AddChild(NpcChoice(link.Groups[1].Value, () => CallNpcServiceLink(key, caption.StartsWith("卖出 ", StringComparison.Ordinal))));
                offset = link.Index + link.Length;
            }
            Words(line[offset..]);
        }
        npcQuestSpacer = npcText.GetChildCount() > 0 && npcText.GetChild(npcText.GetChildCount() - 1).Name == "NpcSpacer"
            ? npcText.GetChild<Control>(npcText.GetChildCount() - 1) : NpcSpacer();
        npcQuestSpacer.Name = "NpcQuestSpacer"; npcQuestSpacer.Visible = lines.Count > 0 && hasQuest;
        if (!npcText.IsAncestorOf(npcQuestSpacer)) npcText.AddChild(npcQuestSpacer);
        var questRow = NpcChoice("查看 任务", () => OpenQuestJournal(npcDialogueId));
        questRow.Name = "NpcQuestRow"; questRow.Visible = hasQuest; npcText.AddChild(questRow);
        npcQuestButton = questRow.GetChild<LinkButton>(0); npcQuestButton.Name = "NpcQuestLink";
    }

    private HBoxContainer NpcChoice(string caption, Action action)
    {
        var (verb, detail) = NpcDialoguePresentation.SplitLink(caption);
        var row = new HBoxContainer { Name = "NpcDialogueChoice" }; row.AddThemeConstantOverride("separation", 6);
        var link = NpcLink(verb, action); link.SetMeta("npc_caption", NpcDialoguePresentation.PlainText(caption));
        link.SizeFlagsVertical = SizeFlags.ShrinkBegin; row.AddChild(link);
        if (detail.Length > 0)
        {
            var font = npcText.GetThemeDefaultFont();
            link.CustomMinimumSize = new Vector2(0, 17);
            var label = NpcWords(detail); label.Name = "NpcLinkDetail";
            var width = font.GetStringSize(NpcDialoguePresentation.PlainText(detail), fontSize: ClientUi.Body).X;
            label.CustomMinimumSize = new Vector2(Math.Min(Math.Max(1, 390 - font.GetStringSize(verb, fontSize: ClientUi.Body).X - 6), width + 1), 17); row.AddChild(label);
        }
        return row;
    }

    private static Control NpcSpacer() => new Control { Name = "NpcSpacer", CustomMinimumSize = new Vector2(0, 17), MouseFilter = MouseFilterEnum.Ignore };

    private RichTextLabel NpcWords(string text)
    {
        var label = new RichTextLabel { Name = "NpcDialogueText", Text = NpcDialoguePresentation.RichText(text), BbcodeEnabled = true,
            FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 17), MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("normal_font_size", ClientUi.Body); label.AddThemeColorOverride("default_color", Colors.White);
        return label;
    }

    private LinkButton NpcLink(string text, Action action)
    {
        var button = new LinkButton { Text = text, Underline = LinkButton.UnderlineMode.OnHover, FocusMode = FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", ClientUi.Body); button.AddThemeColorOverride("font_color", new Color(NpcDialoguePresentation.Accent));
        button.AddThemeColorOverride("font_hover_color", new Color(NpcDialoguePresentation.Accent)); button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.Pressed += () => { action(); _ = PlaySound(10103); }; return button;
    }

    internal void RenderGoods(S.NPCGoods packet)
    {
        lastNpcGoods = packet;
        if (npcCombinedSell) { foreach (var item in packet.List) State.Bind(item); return; }
        Clear(npcText); ClearNpcGoods(); InvalidateNpcPurchase(); repairPanel.Hide(); npc.Show(); npcScroll.ScrollVertical = 0;
        foreach (var item in packet.List) State.Bind(item);
        foreach (var group in packet.List.Where(item => item.Info != null).GroupBy(item => (item.Info.Type, item.Info.FriendlyName)))
        {
            Control entries = npcGoods;
            var hasVariants = group.Count() > 1;
            if (hasVariants)
            {
            var prices = group.Select(item => NpcGoodsPrice(item, packet)).ToArray();
            var range = prices.Min() == prices.Max() ? $"{prices[0]:N0}" : $"{prices.Min():N0}-{prices.Max():N0}";
            var header = new ShopItemButton { Name = "GoodsGroup", Text = $"{group.Key.FriendlyName} · {range} 金币", ToggleMode = true, Expandable = true,
                CustomMinimumSize = new Vector2(0, 30), SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
            header.SetMeta("no_selection_outline", true);
            CellStyle(header, header.TextInset, 0); header.AddThemeFontSizeOverride("font_size", ClientUi.Body);
            header.AddThemeColorOverride("font_color", Colors.White); header.AddThemeColorOverride("font_hover_color", new Color(NpcDialoguePresentation.Accent));
            header.AddThemeColorOverride("font_pressed_color", new Color(NpcDialoguePresentation.Accent)); npcGoods.AddChild(header);
            icons.Add((header, group.First()));
            var variants = new VBoxContainer { Name = "GoodsEntries", Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill }; npcGoods.AddChild(variants);
            variants.AddThemeConstantOverride("separation", 0); entries = variants;
            header.Toggled += expanded => { variants.Visible = expanded; header.QueueRedraw(); };
            }
            foreach (var item in group)
            {
            var button = new ShopItemButton { Name = "GoodsItem", Text = $"{item.Info.FriendlyName} · {NpcGoodsPrice(item, packet):N0} 金币{(packet.Type == PanelType.Craft ? "/次" : "")}", Nested = hasVariants, CustomMinimumSize = new Vector2(0, 30),
                SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None,
                ExpandIcon = true, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
            button.SetMeta("no_selection_outline", true);
            CellStyle(button, button.TextInset, 0); button.AddThemeFontSizeOverride("font_size", ClientUi.Body);
            button.AddThemeColorOverride("font_color", Colors.White); button.AddThemeColorOverride("font_hover_color", new Color(NpcDialoguePresentation.Accent));
            button.AddThemeConstantOverride("icon_max_width", 20);
            ItemTooltip(button, item);
            button.Pressed += () => ConfirmNpcPurchase(item, packet); entries.AddChild(button); icons.Add((button, item));
            }
        }
    }

    private static uint ShopPrice(UserItem item, float rate)
    { var single = item.Clone(); single.Count = 1; return (uint)Math.Clamp(single.BuyPrice() * (double)rate, 0, uint.MaxValue); }

    private uint NpcGoodsPrice(UserItem item, S.NPCGoods goods) => goods.Type == PanelType.Craft ? State.Recipes.GetValueOrDefault(item.UniqueID)?.Gold ?? 0 : ShopPrice(item, goods.Rate);

    private void ClearNpcGoods()
    { icons.RemoveAll(pair => npcGoods.IsAncestorOf(pair.button)); Clear(npcGoods); }

    private void OpenRepair(float rate, bool special) => OpenItemService(special ? PanelType.SpecialRepair : PanelType.Repair, rate);
    private void ProcessNpc() { ProcessNpcTransaction(); ProcessItemService(); ProcessMarket(); }
}
