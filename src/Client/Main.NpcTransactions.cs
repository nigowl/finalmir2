using Godot;
using C = ClientPackets;
using S = ServerPackets;

public partial class Main
{
    private ConfirmationDialog npcTransaction = null!;
    private Label npcTransactionText = null!;
    private SpinBox npcTransactionCount = null!;
    private UserItem? npcTransactionItem;
    private S.NPCGoods? npcTransactionGoods;
    private S.NPCGoods? lastNpcGoods;
    private uint npcTransactionNpc;
    private int npcTransactionMap;
    private bool npcTransactionPending;
    private ulong npcPendingSale;
    private long npcTransactionSentAt;
    private Packet? npcTransactionRequest;
    private ScrollContainer npcCraftScroll = null!;
    private VBoxContainer npcCraftMaterials = null!;
    private Label npcCraftRecipe = null!;
    private readonly Dictionary<int, (CheckBox Box, ulong Item)> npcCraftSlots = new();

    private void BuildNpcTransactions()
    {
        npcTransaction = new ConfirmationDialog { Name = "NpcTransactionDialog", Title = "商品确认", MinSize = new Vector2I(380, 170) };
        game.AddChild(npcTransaction); npcTransaction.GetCancelButton().Text = "取消";
        var content = new VBoxContainer(); content.AddThemeConstantOverride("separation", 8); npcTransaction.AddChild(content);
        npcTransactionText = new Label { CustomMinimumSize = new Vector2(340, 55), AutowrapMode = TextServer.AutowrapMode.WordSmart }; content.AddChild(npcTransactionText);
        npcTransactionCount = new SpinBox { CustomMinimumSize = new Vector2(340, 28), Prefix = "数量 ", MinValue = 1, Step = 1 }; content.AddChild(npcTransactionCount);
        npcCraftScroll = new ScrollContainer { CustomMinimumSize = new Vector2(380, 210), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, Visible = false };
        content.AddChild(npcCraftScroll);
        npcCraftMaterials = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; npcCraftScroll.AddChild(npcCraftMaterials);
        npcCraftRecipe = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(360, 0) };
        npcCraftMaterials.AddChild(npcCraftRecipe);
        npcTransactionCount.ValueChanged += _ => RefreshNpcTransaction();
        npcTransaction.Confirmed += SubmitNpcTransaction;
        npcTransaction.Canceled += InvalidateNpcPurchase;
    }

    private void ConfirmNpcPurchase(UserItem item, S.NPCGoods goods)
    {
        if (AppraisalBusy() || marketPending != null) { Log("正在等待物品操作回执，请稍候。"); return; }
        if (goods.Type == PanelType.Craft && !State.Recipes.ContainsKey(item.UniqueID)) { Log("尚未收到此商品的原配方，请重新连接后再试。"); return; }
        npcTransactionItem = item; npcTransactionGoods = goods;
        npcTransactionCount.MaxValue = goods.Type == PanelType.Craft ? Math.Max(1, item.Info.StackSize / Math.Max(1, (int)item.Count)) :
            goods.Type == PanelType.Buy ? item.Info.StackSize : Math.Min(item.Count, item.Info.StackSize);
        BuildCraftSelection(goods.Type == PanelType.Craft ? State.Recipes[item.UniqueID] : null);
        ShowNpcTransaction();
    }

    private void ConfirmNpcSale(UserItem item)
    {
        if (npcTransactionPending) { Log("正在等待上一次买卖回执，请稍候。"); return; }
        npcTransactionItem = item; npcTransactionGoods = null; npcTransactionCount.MaxValue = item.Count;
        BuildCraftSelection(null);
        ShowNpcTransaction();
    }

    private void ShowNpcTransaction()
    {
        npcTransactionNpc = npcDialogueId; npcTransactionMap = State.Map?.MapIndex ?? -1; npcTransactionCount.Value = 1;
        var craft = npcTransactionGoods?.Type == PanelType.Craft;
        npcTransaction.Title = craft ? "确认制造合成" : npcTransactionGoods != null ? "确认购买" : "确认出售";
        npcTransaction.GetOkButton().Text = craft ? "制作" : npcTransactionGoods != null ? "购买" : "出售";
        npcTransactionCount.Prefix = craft ? "制作次数 " : "数量 ";
        npcTransaction.MinSize = new Vector2I(craft ? 420 : 380, craft ? 420 : 170);
        npcTransaction.Size = npcTransaction.MinSize;
        RefreshNpcTransaction(); npcTransaction.PopupCentered();
    }

    private void RefreshNpcTransaction()
    {
        if (npcTransactionItem is not { } item) return;
        var count = (ushort)Math.Clamp(npcTransactionCount.Value, 1, ushort.MaxValue);
        if (npcTransactionGoods?.Type == PanelType.Craft && State.Recipes.TryGetValue(item.UniqueID, out var recipe))
        {
            npcTransactionText.Text = $"制作 {item.Info.FriendlyName} ×{(uint)recipe.Item.Count * count}（{count}次）？\n费用 {(ulong)recipe.Gold * count:N0} 金币 · 基础成功率 {recipe.Chance}%\n随机失败也扣材料与金币，工具每次消耗1点耐久。";
            npcCraftRecipe.Text = "所需工具：\n" + (recipe.Tools.Count == 0 ? "无" : string.Join("\n", recipe.Tools.Select(tool => tool.Info?.FriendlyName ?? "未知工具"))) +
                "\n所需原料：\n" + (recipe.Ingredients.Count == 0 ? "无" : string.Join("\n", recipe.Ingredients.Select(material => $"{material.Info?.FriendlyName ?? "未知材料"} ×{(uint)material.Count * count}"))) +
                "\n材料栏按原规则自动取用；普通背包仅使用下方勾选项。\n每种原料须由单叠满足，工具和原料不能共用一格。";
            return;
        }
        npcTransactionText.Text = npcTransactionGoods is { } goods ?
            $"购买 {item.Info.FriendlyName} ×{count}？\n单价 {ShopPrice(item, goods.Rate):N0} · 合计 {TransactionPrice(item, count, goods.Rate):N0}\n以商人实际使用的货币结算。" :
            $"出售 {item.Info.FriendlyName} ×{count}？\n预计获得 {SalePrice(item, count):N0} 金币，以商人实际结算为准。";
    }

    private static uint SalePrice(UserItem item, ushort count)
    { var priced = item.Clone(); priced.Count = count; return priced.SellPrice(); }

    private static uint TransactionPrice(UserItem item, ushort count, float rate)
    { var priced = item.Clone(); priced.Count = count; return (uint)Math.Clamp(priced.BuyPrice() * (double)rate, 0, uint.MaxValue); }

    private void SubmitNpcTransaction()
    {
        if (AppraisalBusy() || marketPending != null || npcTransactionItem is not { } item || State.Me?.Dead != false || !npc.Visible ||
            npcDialogueId != npcTransactionNpc || State.Map?.MapIndex != npcTransactionMap || !NearQuestNpc(npcTransactionNpc))
        { InvalidateNpcPurchase(); return; }
        var count = (ushort)Math.Clamp(npcTransactionCount.Value, 1, Math.Min(ushort.MaxValue, npcTransactionCount.MaxValue));
        if (npcTransactionGoods == null && (shopMode != PanelType.Sell ||
            State.User?.Inventory.Concat(State.User.QuestInventory).Any(current => current?.UniqueID == item.UniqueID && current.Count >= count) != true ||
            automation.PendingItem == item.UniqueID || pendingDrop == item.UniqueID)) { InvalidateNpcPurchase(); return; }
        Packet request;
        if (npcTransactionGoods?.Type == PanelType.Craft)
        {
            if (npcCraftSlots.Any(entry => entry.Value.Box.ButtonPressed && State.User?.Inventory.ElementAtOrDefault(entry.Key)?.UniqueID != entry.Value.Item))
            { Log("背包材料位置已变化，请重新选择配方。"); InvalidateNpcPurchase(); return; }
            request = new C.CraftItem { UniqueID = item.UniqueID, Count = count, Slots = npcCraftSlots.Where(entry => entry.Value.Box.ButtonPressed).Select(entry => entry.Key).Order().ToArray() };
        }
        else request = npcTransactionGoods is { } goods ? new C.BuyItem { ItemIndex = item.UniqueID, Count = count, Type = goods.Type } :
            new C.SellItem { UniqueID = item.UniqueID, Count = count };
        npcTransactionRequest = request; npcTransactionPending = true; npcTransactionSentAt = Environment.TickCount64;
        npcPendingSale = request is C.SellItem sale ? sale.UniqueID : 0;
        Send(request);
        InvalidateNpcPurchase();
    }

    private void InvalidateNpcPurchase()
    { npcTransaction?.Hide(); npcTransactionItem = null; npcTransactionGoods = null; }

    private void BuildCraftSelection(ClientRecipeInfo? recipe)
    {
        foreach (var entry in npcCraftSlots.Values) { npcCraftMaterials.RemoveChild(entry.Box); entry.Box.QueueFree(); }
        npcCraftSlots.Clear(); npcCraftScroll.Visible = recipe != null;
        if (recipe == null || State.User == null) return;
        var needed = recipe.Tools.Concat(recipe.Ingredients).Select(item => item.ItemIndex).ToHashSet();
        for (var slot = 0; slot < State.User.Inventory.Length; slot++)
        {
            var item = State.User.Inventory[slot];
            if (item?.Info == null || !needed.Contains(item.ItemIndex)) continue;
            var box = new CheckBox { Text = $"背包{slot + 1}：{item.Info.FriendlyName} ×{item.Count} · 耐久 {item.CurrentDura / 1000m:0.###}", Name = "CraftSlot" + slot };
            ItemTooltip(box, item);
            npcCraftMaterials.AddChild(box); npcCraftSlots[slot] = (box, item.UniqueID);
        }
    }

    private void NpcTransactionPacket(Packet packet)
    {
        if (packet is S.ItemPriceChanged changed)
        {
            if (npcTransactionItem?.ItemIndex == changed.Prices.ItemIndex) InvalidateNpcPurchase();
            if (npc.Visible && lastNpcGoods is { } goods && goods.List.Any(item => item.ItemIndex == changed.Prices.ItemIndex)) RenderGoods(goods);
        }
        if (packet is S.MapChanged or S.Death or S.Disconnect) { lastNpcGoods = null; InvalidateNpcPurchase(); }
        if (npcTransactionPending && (packet is S.SellItem sold && sold.UniqueID == npcPendingSale ||
            npcTransactionRequest is C.BuyItem && packet is S.Chat { Type: ChatType.System or ChatType.System2 } chat &&
            (chat.Message.StartsWith("购买成功", StringComparison.Ordinal) || chat.Message.StartsWith("购买失败", StringComparison.Ordinal))))
            { npcTransactionPending = false; npcTransactionRequest = null; }
        if (npcTransactionRequest is C.CraftItem && packet is S.CraftItem || packet is S.UserInformation and not S.HeroInformation or S.Disconnect or S.LogOutSuccess or S.ReturnToLogin)
        { npcTransactionPending = false; npcTransactionRequest = null; }
    }

    private void ProcessNpcTransaction()
    {
        if (npcTransaction.Visible && (State.Me?.Dead != false || !npc.Visible || !NearQuestNpc(npcTransactionNpc))) InvalidateNpcPurchase();
        if (!npcTransactionPending || Environment.TickCount64 - npcTransactionSentAt < 5000) return;
        npcTransactionSentAt = long.MaxValue / 2; Log("交易或制作回执超时，请重新连接后核对物品和金币；不会自动重复提交。");
    }
}
