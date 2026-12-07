using Crystal.Native;
using Godot;
using C = ClientPackets;

public partial class Main
{
    private ulong selectingAppraisalScroll, selectedAppraisalEquipment;
    private ConfirmationDialog appraisalScrollDialog = null!;

    private void BuildAppraisalScroll()
    {
        appraisalScrollDialog = itemServiceConfirmation;
    }

    private bool AppraisalBusy() => ActiveItemServiceRequest != null || appraisalPending != null || heroItemPending != null || inventoryOrganizer.Pending != null ||
        recyclePending != null || automation.PendingItem != 0 || pendingDrop != 0 || pendingRepair != 0 || npcTransactionPending ||
        publicPurchases.Pending || marketPending != null || State.Trading || State.StorageActive || GuildStorageOpen || State.Me?.Dead != false || SkillPreparationBusy || World.Loading;

    private void BeginAppraisalSelection(UserItem scroll)
    {
        if (AppraisalBusy() || shopMode != null || npc.Visible || publicShop.Visible) { Log("请先结束其他操作，再使用鉴定卷轴。", ChatType.Hint); return; }
        CancelAppraisalSelection(); selectingAppraisalScroll = scroll.UniqueID;
        OpenItemService(PanelType.ScrollAppraise); SetAppraisalCursor(true);
        Log("请将背包中的待鉴定装备拖入鉴定框，再点击确认。", ChatType.Hint);
    }

    private void SelectAppraisalEquipment(UserItem? item)
    {
        if (item == null) return;
        SelectRepairItem(item.UniqueID); ConfirmItemService();
    }

    private void SetAppraisalCursor(bool selecting)
    {
        Input.SetDefaultCursorShape(selecting ? Input.CursorShape.Cross : Input.CursorShape.Arrow);
        foreach (var (button, _) in inventorySlots) button.MouseDefaultCursorShape = selecting ? CursorShape.Cross : CursorShape.Arrow;
    }

    private void CancelAppraisalSelection()
    {
        if (shopMode == PanelType.ScrollAppraise) CloseItemService();
        selectingAppraisalScroll = selectedAppraisalEquipment = 0;
        appraisalScrollDialog?.Hide(); SetAppraisalCursor(false);
    }

    private bool AppraisalSelectionInput(InputEvent input)
    {
        if (selectingAppraisalScroll == 0) return false;
        if (input is InputEventKey { Pressed: true, PhysicalKeycode: Key.Escape } or InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        { CancelAppraisalSelection(); GetViewport().SetInputAsHandled(); return true; }
        return false;
    }
}
