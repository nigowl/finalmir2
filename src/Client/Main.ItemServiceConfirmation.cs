using Crystal.Native;
using Godot;
using C = ClientPackets;
using S = ServerPackets;

public partial class Main
{
    private PanelType itemConfirmMode;
    private ulong itemConfirmId, itemConfirmScroll;
    private uint itemConfirmNpc;
    private int itemConfirmMap;
    private AwakeType itemConfirmAwake;
    private string itemConfirmKey = "";
    private Packet? manualServicePending;
    private Packet? ActiveItemServiceRequest => npcItemPending != null ? npcItemPending : manualServicePending;

    private void ConfirmItemService()
    {
        if (!ItemServiceOpen || shopMode == null || ItemServiceBusy() || repairItem == 0) return;
        if (shopMode == PanelType.Appraise) { RequestAppraisalQuote($"[@APPRAISESELECT_{repairItem}]"); return; }
        var item = State.User?.Inventory.FirstOrDefault(candidate => candidate?.UniqueID == repairItem);
        if (item == null) return;
        itemConfirmMode = shopMode.Value; itemConfirmId = item.UniqueID; itemConfirmScroll = selectingAppraisalScroll;
        itemConfirmNpc = itemServiceNpc; itemConfirmMap = itemServiceMap; itemConfirmKey = "";
        itemConfirmMaterials = shopMode == PanelType.Refine ? refineMaterials.Where(id => id != 0).ToArray() : [];
        itemConfirmAwake = shopMode == PanelType.Awakening ? (AwakeType)(itemServiceAwake.Selected + 1) : AwakeType.None;
        itemServiceQuantity.Visible = shopMode is PanelType.Sell or PanelType.Recycle;
        itemServiceQuantity.MaxValue = Math.Min(item.Count, ushort.MaxValue); itemServiceQuantity.Value = 1;
        itemServiceConfirmation.Title = "确认" + ServiceName(shopMode); itemServiceConfirmation.GetOkButton().Text = ServiceName(shopMode);
        RefreshServiceConfirmation(); itemServiceConfirmation.PopupCentered();
    }

    private void RefreshServiceConfirmation()
    {
        if (itemConfirmKey.Length > 0 || itemConfirmId == 0) return;
        var item = State.User?.Inventory.FirstOrDefault(candidate => candidate?.UniqueID == itemConfirmId);
        if (item == null) return;
        var count = itemServiceQuantity.Visible ? (ushort)Math.Clamp(itemServiceQuantity.Value, 1, item.Count) : (ushort)1;
        var portion = item.Clone(); portion.Count = count;
        itemServiceConfirmationText.Text = $"{ServiceName(itemConfirmMode)}「{item.Info.FriendlyName}」×{count}？\n{ServicePriceText(portion)}" +
            (itemConfirmMode == PanelType.Refine ? $"\n已选材料{itemConfirmMaterials.Length}格，每格消耗1件。" : "") +
            (itemConfirmMode is PanelType.Refine or PanelType.CheckRefine ? "\n升级按原规则消耗材料、等待加工，检验可能损坏装备。" : "");
    }

    private void ShowAppraisalQuote(List<string> page, string key)
    {
        itemConfirmMode = PanelType.Appraise; itemConfirmId = key == "[@APPRAISEALLCONFIRM]" ? 0 : repairItem;
        itemConfirmNpc = itemServiceNpc; itemConfirmMap = itemServiceMap; itemConfirmKey = key;
        itemServiceQuantity.Hide(); itemServiceConfirmation.Title = "确认鉴定";
        itemServiceConfirmationText.Text = string.Join("\n", page.Where(line => !line.Contains("/@", StringComparison.Ordinal)));
        itemServiceConfirmation.GetOkButton().Text = key == "[@APPRAISEALLCONFIRM]" ? "全部鉴定" : "鉴定";
        itemServiceConfirmation.PopupCentered();
    }

    private void CancelServiceConfirmation()
    {
        var cancelQuote = itemConfirmKey.Length > 0 && itemConfirmNpc == npcDialogueId && NearQuestNpc(itemConfirmNpc);
        itemConfirmKey = ""; itemConfirmId = 0;
        if (shopMode == PanelType.ScrollAppraise) CancelAppraisalSelection();
        else if (cancelQuote) CallNpcLink("[@APPRAISE]");
    }

    private void SubmitItemService()
    {
        if (!ItemServiceOpen || shopMode != itemConfirmMode || ItemServiceBusy() || State.Map?.MapIndex != itemConfirmMap ||
            itemConfirmNpc != 0 && (npcDialogueId != itemConfirmNpc || !NearQuestNpc(itemConfirmNpc))) return;
        if (itemConfirmMode == PanelType.Appraise && itemConfirmKey.Length > 0)
        { var key = itemConfirmKey; itemConfirmKey = ""; CallNpcLink(key); return; }
        var item = State.User?.Inventory.FirstOrDefault(candidate => candidate?.UniqueID == itemConfirmId);
        if (item == null || repairItem != item.UniqueID) return;
        var count = itemServiceQuantity.Visible ? (ushort)Math.Clamp(itemServiceQuantity.Value, 1, Math.Min(item.Count, ushort.MaxValue)) : (ushort)1;
        if (itemConfirmMode == PanelType.ScrollAppraise)
        {
            if (!EquipmentAppraisal.Pending(item) || State.User!.Inventory.Any(scroll => scroll?.UniqueID == itemConfirmScroll && scroll.Count > 0 && EquipmentAppraisal.IsScroll(scroll.Info)) != true) return;
            var request = new C.AppraiseEquipment { ItemID = item.UniqueID, ScrollID = itemConfirmScroll };
            appraisalPending = request; appraisalItem = item.UniqueID; appraisalSent = Environment.TickCount64; appraisalUnknown = false;
            CancelAppraisalSelection(); Send(request); return;
        }
        if (itemConfirmMode == PanelType.Sell)
        {
            manualServicePending = new C.SellItem { UniqueID = item.UniqueID, Count = count };
            npcTransactionPending = true; npcPendingSale = item.UniqueID; npcTransactionSentAt = Environment.TickCount64;
        }
        else if (itemConfirmMode == PanelType.Recycle)
        {
            if (!settingsSaveTimer.IsStopped() && !SaveSettings()) return;
            var reason = ItemRecycling.Rejection(item, allowUnidentified: preferences.ForItem(item.Info.FriendlyName).HasFlag(ItemActions.Recycle),
                protectAboveQuality: preferences.RecycleEquipmentQualityProtection ? preferences.RecycleEquipmentProtectAboveQuality : null);
            if (reason.Length > 0) { Log(reason); return; }
            recyclePending = new C.RecycleItem { RequestId = ++recycleSequence, UniqueID = item.UniqueID, Count = count,
                BelowQuality = !preferences.RecycleEquipmentQualityProtection || preferences.RecycleEquipmentProtectAboveQuality == EquipmentGrade.Supreme
                    ? EquipmentGrade.Legacy : (EquipmentGrade)((byte)preferences.RecycleEquipmentProtectAboveQuality + 1) };
            recycleSentAt = Environment.TickCount64; manualServicePending = recyclePending;
        }
        else
        {
            if (!Assets.SupportsNpcItemServices) { Log("当前服务端未支持此物品界面，请配套更新。"); return; }
            npcItemPending = new C.NpcItemService { RequestId = ++npcItemSequence, UniqueID = item.UniqueID, NpcID = itemConfirmNpc,
                Service = itemConfirmMode, AwakeType = itemConfirmAwake, Materials = itemConfirmMaterials };
            pendingRepair = item.UniqueID;
        }
        npcItemSent = Environment.TickCount64; npcItemUnknown = false;
        Send(ActiveItemServiceRequest!); RefreshRepair();
    }
}
