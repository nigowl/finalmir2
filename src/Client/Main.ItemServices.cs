using System.Text.RegularExpressions;
using Crystal.Native;
using Godot;
using C = ClientPackets;
using S = ServerPackets;

public partial class Main
{
    private ConfirmationDialog itemServiceConfirmation = null!;
    private Label itemServiceHint = null!, itemServiceNotice = null!, itemServiceConfirmationText = null!;
    private Button itemServiceAll = null!, itemServiceRefresh = null!;
    private OptionButton itemServiceAwake = null!;
    private SpinBox itemServiceQuantity = null!;
    private uint itemServiceNpc;
    private int itemServiceMap, npcItemSequence;
    private bool itemServiceQuoting, npcItemUnknown;
    private C.NpcItemService? npcItemPending;
    private long npcItemSent;
    private readonly HashSet<string> itemServiceLinks = new(StringComparer.Ordinal);
    private bool ItemServiceOpen => repairPanel?.Visible == true;
    private bool ItemServicePausesAutomation => ActiveItemServiceRequest != null || npcTransactionRequest != null || marketPending != null;

    private static string ServiceName(PanelType? mode) => mode switch {
        PanelType.Appraise => "装备鉴定", PanelType.ScrollAppraise => "卷轴鉴定", PanelType.Recycle => "物品回收",
        PanelType.Repair => "装备修理", PanelType.SpecialRepair => "特殊修理", PanelType.Refine => "装备升级",
        PanelType.CheckRefine => "升级检验", PanelType.Awakening => "装备觉醒", PanelType.Disassemble => "装备分解",
        PanelType.Downgrade => "觉醒降级", PanelType.Reset => "属性重置", PanelType.ReplaceWedRing => "更换婚戒",
        PanelType.Sell => "出售物品", _ => "物品服务" };

    private void BuildItemServices()
    {
        repairPanel = Panel(game, 376, 40, 316, 248); repairPanel.Name = "ItemServiceWindow"; repairPanel.Hide();
        WindowTitle(repairPanel, "物品服务", 260);
        ArtButton(repairPanel, "Prguse2", 360, 289, 4, "关闭物品服务", CloseItemService);
        itemServiceHint = Text(repairPanel, "将背包物品拖入下方方格，再确认操作。", 12, 36, 290);
        itemServiceHint.AddThemeFontSizeOverride("font_size", 10);
        repairCell = new ItemTipButton { Name = "RepairCell", Position = new Vector2(20, 68), Size = new Vector2(60, 60), ExpandIcon = true, FocusMode = FocusModeEnum.None };
        ItemServiceCellBorder(repairCell, 6);
        repairPanel.AddChild(repairCell); repairCell.Pressed += () => { if (!ItemServiceBusy()) { repairItem = 0; RefreshRepair(); } };
        repairInfo = Text(repairPanel, "← 将物品拖入此格", 94, 70, 202); repairInfo.Size = new Vector2(202, 73); repairInfo.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        repairInfo.AddThemeFontSizeOverride("font_size", 10);
        itemServiceAwake = new OptionButton { Position = new Vector2(94, 145), Size = new Vector2(202, 26) }; repairPanel.AddChild(itemServiceAwake);
        foreach (var label in new[] { "攻击", "魔法", "道术", "防御", "魔御", "生命/魔法" }) itemServiceAwake.AddItem(label);
        itemServiceNotice = Text(repairPanel, "", 12, 176, 292); itemServiceNotice.AddThemeFontSizeOverride("font_size", 10); itemServiceNotice.ClipText = true;
        itemServiceAll = Button(repairPanel, "全部鉴定", 12, 218, 142, () => RequestAppraisalQuote("[@APPRAISEALLSELECT]"));
        repairConfirm = Button(repairPanel, "确认操作", 162, 218, 142, ConfirmItemService);
        itemServiceRefresh = Button(repairPanel, "刷新", 20, 145, 60, () => CallNpcLink("[@APPRAISE]"));
        BuildRefineMaterials();
        itemServiceConfirmation = new ConfirmationDialog { Name = "ItemServiceConfirmation", Title = "确认操作", MinSize = new Vector2I(380, 170) };
        game.AddChild(itemServiceConfirmation); itemServiceConfirmation.GetCancelButton().Text = "取消";
        var content = new VBoxContainer(); content.AddThemeConstantOverride("separation", 8); itemServiceConfirmation.AddChild(content);
        itemServiceConfirmationText = new Label { CustomMinimumSize = new Vector2(340, 64), AutowrapMode = TextServer.AutowrapMode.WordSmart }; content.AddChild(itemServiceConfirmationText);
        itemServiceQuantity = new SpinBox { MinValue = 1, Step = 1, Prefix = "数量 ", CustomMinimumSize = new Vector2(340, 28) }; content.AddChild(itemServiceQuantity);
        itemServiceQuantity.ValueChanged += _ => RefreshServiceConfirmation();
        itemServiceConfirmation.Confirmed += SubmitItemService; itemServiceConfirmation.Canceled += CancelServiceConfirmation;
        itemServiceConfirmation.CloseRequested += CancelServiceConfirmation; Draggable(repairPanel);
    }

    private bool ItemServiceBusy() => ActiveItemServiceRequest != null || AppraisalBusy() || itemServiceQuoting;

    private void OpenItemService(PanelType mode, float rate = 1, bool refining = false)
    {
        if (ActiveItemServiceRequest != null || appraisalPending != null || recyclePending != null || pendingRepair != 0) return;
        shopMode = mode; repairRate = rate; repairItem = 0; Array.Clear(refineMaterials);
        refineMaterialsPanel.Visible = mode == PanelType.Refine;
        repairPanel.Size = new Vector2(316, mode == PanelType.Refine ? 368 : 248);
        repairConfirm.Position = new Vector2(162, repairPanel.Size.Y - 30);
        itemServiceAll.Position = new Vector2(12, repairPanel.Size.Y - 30);
        itemServiceNpc = mode is PanelType.ScrollAppraise or PanelType.Recycle ? 0 : npcDialogueId;
        itemServiceMap = State.Map?.MapIndex ?? -1; itemServiceQuoting = false;
        repairPanel.GetNode<Label>("WindowTitle").Text = ServiceName(mode);
        itemServiceAwake.Visible = mode == PanelType.Awakening;
        itemServiceAll.Visible = itemServiceRefresh.Visible = mode == PanelType.Appraise;
        repairConfirm.Text = ServiceName(mode); itemServiceNotice.Text = refining ? "已有装备正在升级，请先与NPC交谈取回。" : "";
        repairCell.MouseDefaultCursorShape = mode is PanelType.Appraise or PanelType.ScrollAppraise ? CursorShape.Cross :
            mode is PanelType.Repair or PanelType.SpecialRepair ? CursorShape.CanDrop : CursorShape.Arrow;
        if (itemServiceNpc != 0) npc.Hide(); CancelItemDrag(); OpenInventoryPair(repairPanel); RefreshRepair();
    }

    private void CloseItemService()
    {
        repairPanel?.Hide(); itemServiceConfirmation?.Hide(); itemServiceQuoting = false; repairItem = 0;
        Array.Clear(refineMaterials); shopMode = null; selectingAppraisalScroll = selectedAppraisalEquipment = 0;
        if (inventorySlots != null) SetAppraisalCursor(false);
    }

    private void SelectRepairItem(ulong id)
    {
        if (!ItemServiceOpen || ItemServiceBusy()) return;
        var item = State.User?.Inventory.FirstOrDefault(candidate => candidate?.UniqueID == id);
        if (item?.Info == null || pendingDrop == id || inventoryOrganizer.Locked(id)) return;
        if (shopMode is PanelType.Appraise or PanelType.ScrollAppraise && !EquipmentAppraisal.Pending(item)) { Log("请拖入未鉴定装备。"); return; }
        if (shopMode == PanelType.Appraise && !itemServiceLinks.Contains($"[@APPRAISESELECT_{id}]")) { Log("此装备尚未报价，请刷新鉴定列表。"); return; }
        if (shopMode is PanelType.Repair or PanelType.SpecialRepair && (item.MaxDura == 0 || item.Info.Bind.HasFlag(BindMode.DontRepair) ||
            shopMode == PanelType.SpecialRepair && item.Info.Bind.HasFlag(BindMode.NoSRepair))) { Log("该物品不能进行此类修理。"); return; }
        if (shopMode == PanelType.Recycle)
        {
            var reason = ItemRecycling.Rejection(item, allowUnidentified: preferences.ForItem(item.Info.FriendlyName).HasFlag(ItemActions.Recycle),
                protectAboveQuality: preferences.RecycleEquipmentQualityProtection ? preferences.RecycleEquipmentProtectAboveQuality : null);
            if (reason.Length > 0) { Log(reason); return; }
        }
        if (refineMaterials.Contains(id)) { Log("该物品已选作材料，请先移除。"); return; }
        repairItem = id; RefreshRepair();
    }

    private void RefreshRepair()
    {
        var item = State.User?.Inventory.FirstOrDefault(candidate => candidate?.UniqueID == repairItem);
        icons.RemoveAll(pair => pair.button == repairCell); repairCell.Icon = null; ItemTooltip(repairCell, item, "将背包物品拖入此格");
        if (item != null) icons.Add((repairCell, item)); else repairItem = 0;
        repairInfo.Text = item == null ? "← 将物品拖入此格" : $"{item.Info.FriendlyName}\n{ServicePriceText(item)}";
        repairConfirm.Disabled = item == null || ItemServiceBusy() || shopMode is PanelType.Repair or PanelType.SpecialRepair && item.CurrentDura >= item.MaxDura;
        RefreshRefineMaterials();
        itemServiceAll.Disabled = ItemServiceBusy() || !State.User!.Inventory.Any(EquipmentAppraisal.Pending);
    }

    private string ServicePriceText(UserItem item) => shopMode switch {
        PanelType.Appraise => $"费用 {EquipmentAppraisal.Price(item):N0} 金币，确认前由大师报价。",
        PanelType.ScrollAppraise => "消耗1张装备鉴定卷轴，不另扣金币。",
        PanelType.Recycle => $"预计回收 {item.RecyclePrice():N0} 金币。",
        PanelType.Sell => $"预计出售 {item.SellPrice():N0} 金币，以原商人结算为准。",
        PanelType.Repair or PanelType.SpecialRepair => $"耐久 {item.CurrentDura / 1000}/{item.MaxDura / 1000}\n费用 {(uint)Math.Clamp(item.RepairPrice() * (double)repairRate * (shopMode == PanelType.SpecialRepair ? 3 : 1), 0, uint.MaxValue):N0} 金币。",
        PanelType.Refine or PanelType.ReplaceWedRing => $"费用 {(ulong)Math.Max(0, item.Info.RequiredAmount * 10 * (double)repairRate):N0} 金币；按原NPC规则处理。",
        PanelType.Disassemble => $"费用 {item.DisassemblePrice():N0} 金币；装备会被分解。",
        PanelType.Reset => $"费用 {item.ResetPrice():N0} 金币；清除原附加属性。",
        PanelType.Downgrade => $"费用 {item.DowngradePrice():N0} 金币；按原觉醒规则降级。",
        PanelType.Awakening => $"费用 {item.AwakeningPrice():N0} 金币，并消耗原规则材料；有失败风险。",
        _ => "按当前NPC的原规则处理。" };

    private bool RenderAppraisalService(List<string> page)
    {
        var links = page.SelectMany(line => Regex.Matches(line, @"<+[^<>]+/(@[^<>/]+)(?:/[^<>]*)?>+").Select(match => "[" + match.Groups[1].Value + "]")).ToArray();
        var confirm = links.FirstOrDefault(link => link.StartsWith("[@APPRAISECONFIRM_", StringComparison.Ordinal) || link == "[@APPRAISEALLCONFIRM]");
        if (confirm != null)
        {
            if (ItemServiceOpen && shopMode == PanelType.Appraise && itemServiceNpc == npcDialogueId)
            { npc.Hide(); itemServiceQuoting = false; ShowAppraisalQuote(page, confirm); }
            return true;
        }
        if (!links.Contains("[@APPRAISEALLSELECT]")) return false;
        itemServiceLinks.Clear(); itemServiceLinks.UnionWith(links); OpenItemService(PanelType.Appraise);
        itemServiceNotice.Text = page.FirstOrDefault() ?? ""; return true;
    }

    private void RequestAppraisalQuote(string key)
    {
        if (!ItemServiceOpen || shopMode != PanelType.Appraise || ItemServiceBusy() || !itemServiceLinks.Contains(key) || !NearQuestNpc(itemServiceNpc)) return;
        itemServiceQuoting = true; repairConfirm.Disabled = itemServiceAll.Disabled = true;
        CallNpcLink(key);
    }

    private void ProcessItemService()
    {
        if (ItemServiceOpen && (State.Me?.Dead != false || State.Trading || State.StorageActive || itemServiceMap != State.Map?.MapIndex ||
            itemServiceNpc != 0 && (itemServiceNpc != npcDialogueId || !NearQuestNpc(itemServiceNpc)))) CloseItemService();
        if (ActiveItemServiceRequest != null && !npcItemUnknown && Environment.TickCount64 - npcItemSent >= 5000)
        { npcItemUnknown = true; Log("物品服务回执未知，已保留资产锁且不会重发；请重新登录核对。", ChatType.Hint); }
        if (repairRevision != State.InventoryRevision && ItemServiceOpen) { repairRevision = State.InventoryRevision; RefreshRepair(); }
    }

    private void ItemServicePacket(Packet packet)
    {
        if (packet is S.NpcItemServiceResult result && npcItemPending is { } request && request.RequestId == result.RequestId && request.UniqueID == result.UniqueID)
        { if (request.Service == PanelType.Refine) Array.Clear(refineMaterials); npcItemPending = null; pendingRepair = 0; npcItemUnknown = false; if (result.Message.Length > 0) Log(result.Message, ChatType.Hint); if (ItemServiceOpen) RefreshRepair(); }
        if (manualServicePending is C.SellItem sale && packet is S.SellItem sold && sold.UniqueID == sale.UniqueID ||
            manualServicePending is C.RecycleItem recycling && packet is S.RecycleItemResult recycled && recycled.RequestId == recycling.RequestId && recycled.UniqueID == recycling.UniqueID)
        { manualServicePending = null; npcItemUnknown = false; if (ItemServiceOpen) RefreshRepair(); }
        if (packet is S.MapChanged or S.Death) CloseItemService();
        if (packet is S.UserInformation and not S.HeroInformation or S.Disconnect or S.LogOutSuccess or S.ReturnToLogin)
        { npcItemPending = null; manualServicePending = null; pendingRepair = 0; npcItemUnknown = false; CloseItemService(); }
    }
}
