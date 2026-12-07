using Crystal.Native;
using Godot;
using C = ClientPackets;
using S = ServerPackets;

public partial class Main
{
    private Control market = null!;
    private VBoxContainer marketRows = null!;
    private LineEdit marketSearch = null!;
    private CheckBox marketMine = null!;
    private Label marketStatus = null!, marketPageLabel = null!, marketConfirmText = null!;
    private Button marketPrevious = null!, marketNext = null!;
    private ConfirmationDialog marketConfirmation = null!;
    private OptionButton marketItemChoice = null!;
    private SpinBox marketPrice = null!;
    private readonly List<List<ClientAuction>> marketPages = new();
    private readonly List<ulong> marketConsignItems = new();
    private int marketPage, marketPageCount, marketRequestedPage, marketMap;
    private uint marketNpc, marketLinkNpc;
    private string marketLink = "";
    private bool marketQueryWaiting, marketConsignAfterOpen, marketLoadedMine;
    private long marketQueryAt, marketNextQuery, marketSentAt, marketRefreshAt;
    private Packet? marketPending, marketCandidate;
    private ulong marketPendingItem;

    private void BuildMarket()
    {
        market = Panel(game, 180, 55, 650, 455); market.Name = "NpcMarket"; market.Hide(); Draggable(market);
        WindowTitle(market, "寄售市场", 570);
        ArtButton(market, "Prguse2", 360, 622, 4, "关闭寄售", CloseMarket);
        marketSearch = new LineEdit { Name = "MarketSearch", Position = new(12, 35), Size = new(298, 28), PlaceholderText = "搜索原名或精确中文名" }; market.AddChild(marketSearch);
        Button(market, "搜索 / 刷新", 320, 35, 118, () => SearchMarket(marketMine.ButtonPressed));
        marketMine = new CheckBox { Text = "我的寄售", Position = new(452, 35), Size = new(180, 28) }; market.AddChild(marketMine);
        marketMine.Toggled += SearchMarket; marketSearch.TextSubmitted += _ => SearchMarket(marketMine.ButtonPressed);
        var scroll = new ScrollContainer { Position = new(12, 73), Size = new(626, 295), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; market.AddChild(scroll);
        marketRows = new VBoxContainer { Name = "MarketRows", SizeFlagsHorizontal = SizeFlags.ExpandFill }; scroll.AddChild(marketRows);
        marketPrevious = Button(market, "上一页", 12, 377, 100, () => ShowMarketPage(marketPage - 1));
        marketPageLabel = Text(market, "", 130, 382, 350);
        marketNext = Button(market, "下一页", 538, 377, 100, () => ShowMarketPage(marketPage + 1));
        Button(market, "上架物品", 12, 417, 112, OpenMarketConsign);
        marketStatus = Text(market, "整叠寄售，费用和成交均以原服回执为准。", 135, 422, 503); marketStatus.AddThemeFontSizeOverride("font_size", 10); marketStatus.ClipText = true;
        marketConfirmation = new ConfirmationDialog { Name = "MarketConfirmation", Title = "寄售确认", MinSize = new(440, 220) }; game.AddChild(marketConfirmation);
        marketConfirmation.GetCancelButton().Text = "取消"; marketConfirmation.GetOkButton().Text = "确认";
        var content = new VBoxContainer(); content.AddThemeConstantOverride("separation", 8); marketConfirmation.AddChild(content);
        marketConfirmText = new Label { CustomMinimumSize = new(400, 70), AutowrapMode = TextServer.AutowrapMode.WordSmart }; content.AddChild(marketConfirmText);
        marketItemChoice = new OptionButton { Name = "MarketConsignItem", CustomMinimumSize = new(400, 28) }; content.AddChild(marketItemChoice);
        marketPrice = new SpinBox { Name = "MarketConsignPrice", MinValue = Globals.MinConsignment, MaxValue = Globals.MaxConsignment, Step = 1, Prefix = "整叠售价 ", CustomMinimumSize = new(400, 28) }; content.AddChild(marketPrice);
        marketConfirmation.Confirmed += SubmitMarket; marketConfirmation.Canceled += () => marketCandidate = null;
    }

    private bool MarketSession => market.Visible && marketNpc == npcDialogueId && State.Map?.MapIndex == marketMap && NearQuestNpc(marketNpc);

    private void CloseMarket()
    {
        market?.Hide(); marketConfirmation?.Hide(); marketCandidate = null; marketQueryWaiting = false; marketRefreshAt = 0; marketConsignAfterOpen = false;
    }

    private void RememberMarketLink(List<string> page)
    {
        marketLink = ""; marketLinkNpc = npcDialogueId;
        foreach (var line in NpcDialoguePresentation.Normalize(page))
        foreach (System.Text.RegularExpressions.Match link in NpcDialoguePresentation.Links.Matches(line))
        {
            var key = "[@" + link.Groups[2].Value.Split('/')[0] + "]";
            if (key.Equals("[@MARKET]", StringComparison.OrdinalIgnoreCase)) marketLink = key;
        }
    }

    private void OpenConsignFromNpc()
    {
        // CONSIGN不授权资产操作；只能沿当前对白实际给出的MARKET链接进入。
        if (marketLinkNpc != npcDialogueId || marketLink.Length == 0)
        { Log("请先从该NPC对白中的寄售市场入口进入，再选择上架物品。", ChatType.Hint); return; }
        marketConsignAfterOpen = true; Send(new C.CallNPC { ObjectID = npcDialogueId, Key = marketLink });
    }

    private void SearchMarket(bool mine)
    {
        if (!MarketSession || marketPending != null || marketQueryWaiting || Environment.TickCount64 < marketNextQuery)
        { marketMine.SetPressedNoSignal(marketLoadedMine); return; }
        var match = marketSearch.Text.Trim();
        var names = State.Items.Values.Where(info => info.FriendlyName.Equals(match, StringComparison.OrdinalIgnoreCase)).Select(info => info.Name).Distinct().ToArray();
        if (names.Length == 1) match = names[0];
        marketQueryWaiting = true; marketRequestedPage = 0; marketQueryAt = Environment.TickCount64; marketNextQuery = marketQueryAt + Globals.SearchDelay + 50;
        marketStatus.Text = "正在读取寄售列表…";
        Send(new C.MarketSearch { Match = match, Type = ItemType.Nothing, Usermode = mine, MarketType = MarketPanelType.Consign });
    }

    private void ShowMarketPage(int page)
    {
        if (!MarketSession || page < 0 || page >= marketPageCount || marketPending != null || marketQueryWaiting) return;
        if (page < marketPages.Count) { marketPage = page; RenderMarketRows(); return; }
        if (page != marketPages.Count || Environment.TickCount64 < marketNextQuery) return;
        marketQueryWaiting = true; marketRequestedPage = page; marketQueryAt = Environment.TickCount64; marketNextQuery = marketQueryAt + Globals.SearchDelay + 50;
        Send(new C.MarketPage { Page = page });
    }

    private void RenderMarketRows()
    {
        icons.RemoveAll(pair => marketRows.IsAncestorOf(pair.button)); Clear(marketRows);
        if (marketPage >= marketPages.Count) return;
        foreach (var listing in marketPages[marketPage])
        {
            State.Bind(listing.Item); var item = listing.Item;
            if (item.Info == null) continue;
            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; marketRows.AddChild(row);
            var status = listing.Seller switch { "Sold" => "已售出", "Expired" => "已到期", "For Sale" => "寄售中", "Bid Met" => "已出价", "No Bid" => "未出价", _ => listing.Seller };
            var button = new ShopItemButton { Text = $"{item.Info.FriendlyName} ×{item.Count} · {listing.Price:N0} 金币 · {status}", CustomMinimumSize = new(0, 30),
                SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = HorizontalAlignment.Left, ClipText = true, FocusMode = FocusModeEnum.None };
            CellStyle(button, button.TextInset, 0); button.AddThemeFontSizeOverride("font_size", ClientUi.Body); ItemTooltip(button, item); row.AddChild(button); icons.Add((button, item));
            var mine = marketLoadedMine;
            var action = new Button { Text = mine ? listing.Seller == "Sold" ? "领取售款" : "取消 / 取回" : listing.ItemType == MarketItemType.Consign ? "购买" : "拍卖", CustomMinimumSize = new(94, 28),
                Disabled = listing.ItemType != MarketItemType.Consign, FocusMode = FocusModeEnum.None }; row.AddChild(action);
            action.Pressed += () => ConfirmMarketAction(mine ? new C.MarketGetBack { AuctionID = listing.AuctionID, Mode = MarketCollectionMode.Any } :
                new C.MarketBuy { AuctionID = listing.AuctionID }, mine ? listing.Seller == "Sold" ? $"领取 {item.Info.FriendlyName} 的售款？\n原服扣除佣金后结算。" :
                    $"取消寄售并取回 {item.Info.FriendlyName} ×{item.Count}？\n上架手续费不退还。" : $"购买 {item.Info.FriendlyName} ×{item.Count}？\n共 {listing.Price:N0} 金币，以原服回执为准。", item.UniqueID);
        }
        marketPageLabel.Text = $"第 {marketPage + 1} / {Math.Max(1, marketPageCount)} 页";
        marketPrevious.Disabled = marketPage == 0; marketNext.Disabled = marketPage + 1 >= marketPageCount;
        marketStatus.Text = "整叠寄售；上架手续费 " + Globals.ConsignmentCost.ToString("N0") + " 金币。";
    }

    private void OpenMarketConsign()
    {
        if (!MarketSession || AppraisalBusy() || marketQueryWaiting) return;
        marketItemChoice.Clear(); marketConsignItems.Clear();
        foreach (var item in State.User!.Inventory)
        {
            if (item?.Info == null || item.Info.Bind.HasFlag(BindMode.DontSell) || item.Info.Bind.HasFlag(BindMode.DontTrade) || item.RentalInformation != null) continue;
            marketConsignItems.Add(item.UniqueID); marketItemChoice.AddItem($"{item.Info.FriendlyName} ×{item.Count} · 编号 {item.UniqueID}");
        }
        if (marketConsignItems.Count == 0) { Log("普通背包没有可寄售物品。"); return; }
        marketCandidate = new C.ConsignItem { Type = MarketPanelType.Consign };
        marketConfirmText.Text = $"将所选整件或整叠物品寄售 {Globals.ConsignmentLength} 天？\n手续费 {Globals.ConsignmentCost:N0} 金币，上架成功后扣除。\n整叠售价范围 {Globals.MinConsignment:N0}–{Globals.MaxConsignment:N0} 金币。";
        marketItemChoice.Show(); marketPrice.Show(); marketConfirmation.PopupCentered();
    }

    private void ConfirmMarketAction(Packet request, string text, ulong item)
    {
        if (!MarketSession || AppraisalBusy() || marketQueryWaiting) return;
        marketCandidate = request; marketPendingItem = item; marketConfirmText.Text = text;
        marketItemChoice.Hide(); marketPrice.Hide(); marketConfirmation.PopupCentered();
    }

    private void SubmitMarket()
    {
        if (!MarketSession || AppraisalBusy() || marketQueryWaiting || marketCandidate is not { } request) return;
        if (request is C.ConsignItem consign)
        {
            if (marketItemChoice.Selected < 0 || marketItemChoice.Selected >= marketConsignItems.Count) return;
            consign.UniqueID = marketConsignItems[marketItemChoice.Selected]; consign.Price = (uint)marketPrice.Value;
            if (State.User!.Inventory.All(item => item?.UniqueID != consign.UniqueID)) { Log("物品已变化，请重新选择。"); return; }
        }
        marketCandidate = null; marketPending = request; marketSentAt = Environment.TickCount64;
        marketStatus.Text = "等待原服交易回执；请勿重复提交。"; Send(request);
    }

    private void CompleteMarket(bool success)
    {
        marketPending = null; marketPendingItem = 0;
        if (success) marketRefreshAt = Environment.TickCount64 + Globals.SearchDelay + 50;
    }

    private void MarketPacket(Packet packet)
    {
        if (packet is S.UserInformation and not S.HeroInformation or S.Disconnect or S.LogOutSuccess or S.ReturnToLogin)
        { CloseMarket(); marketPending = null; marketLink = ""; return; }
        if (packet is S.MapChanged or S.Death) { CloseMarket(); marketLink = ""; }
        if (packet is S.NPCConsign) OpenConsignFromNpc();
        if (packet is S.NPCMarket first && State.User != null && NearQuestNpc(npcDialogueId))
        {
            marketNpc = npcDialogueId; marketMap = State.Map?.MapIndex ?? -1;
            marketQueryWaiting = false; marketRefreshAt = 0; marketNextQuery = Environment.TickCount64 + Globals.SearchDelay + 50;
            marketPage = 0; marketPageCount = Math.Max(1, first.Pages); marketPages.Clear(); marketPages.Add(first.Listings);
            marketLoadedMine = first.UserMode; marketMine.SetPressedNoSignal(first.UserMode);
            npc.Hide(); CloseItemService(); market.Show(); RenderMarketRows();
            if (marketConsignAfterOpen) { marketConsignAfterOpen = false; OpenMarketConsign(); }
        }
        if (packet is S.NPCMarketPage page && marketQueryWaiting && MarketSession && marketRequestedPage == marketPages.Count)
        { marketQueryWaiting = false; marketPages.Add(page.Listings); marketPage = marketRequestedPage; RenderMarketRows(); }
        if (packet is S.ConsignItem result && marketPending is C.ConsignItem sent && result.UniqueID == sent.UniqueID)
        { CompleteMarket(result.Success); Log(result.Success ? "寄售上架成功，已交由原服托管。" : "上架失败，请检查绑定限制、手续费与NPC会话。", ChatType.Hint); }
        if (packet is S.MarketSuccess success && marketPending != null)
        { CompleteMarket(true); Log(success.Message, ChatType.Hint); }
        if (packet is S.GainedItem gained && marketPending is C.MarketGetBack && gained.Item.UniqueID == marketPendingItem)
        { CompleteMarket(true); Log("寄售物品已取回。", ChatType.Hint); }
        if (packet is S.MarketFail fail)
        {
            CompleteMarket(false);
            Log("寄售操作失败：" + (fail.Reason switch { 0 => "角色已死亡", 1 => "商人会话已失效", 2 => "物品已售出", 3 => "物品已到期或下架", 4 => "金币不足", 5 => "背包空间或负重不足", 6 => "不能购买自己的物品", 7 => "商人太远或物品已变化", 8 => "金币超过上限", 9 => "出价无效", _ => "请重新查询物品状态" }) + "。", ChatType.Hint);
        }
    }

    private void ProcessMarket()
    {
        var now = Environment.TickCount64;
        if (market.Visible && !MarketSession) CloseMarket();
        if (marketQueryWaiting && now - marketQueryAt >= 5000) { marketQueryWaiting = false; marketStatus.Text = "列表未返回，可手动刷新；不会重复资产操作。"; }
        if (marketPending != null && now - marketSentAt >= 5000)
        { marketSentAt = long.MaxValue / 2; Log("寄售回执未知，已保留操作锁；请重新连接后核对物品和金币，不会自动重发。", ChatType.Hint); }
        if (marketRefreshAt != 0 && now >= marketRefreshAt && MarketSession && marketPending == null && !marketQueryWaiting)
        { marketRefreshAt = 0; SearchMarket(marketMine.ButtonPressed); }
    }
}
