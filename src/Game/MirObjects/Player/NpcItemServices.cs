using C = ClientPackets;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private (int, uint, ulong, PanelType, AwakeType, string)? lastNpcServiceRequest;
    private S.NpcItemServiceResult lastNpcServiceResult;

    public void NpcItemService(C.NpcItemService request)
    {
        var identity = (request.RequestId, request.NpcID, request.UniqueID, request.Service, request.AwakeType, string.Join(",", request.Materials));
        if (lastNpcServiceRequest == identity) { if (lastNpcServiceResult != null) Enqueue(lastNpcServiceResult); return; }
        var reply = new S.NpcItemServiceResult { RequestId = request.RequestId, UniqueID = request.UniqueID };
        void Reject(string message) { reply.Message = message; if (lastNpcServiceRequest == identity) lastNpcServiceResult = reply; Enqueue(reply); }
        if (request.RequestId <= 0 || lastNpcServiceRequest is { } previous && request.RequestId <= previous.Item1)
        { Reject("请求已过期，请重新登录核对物品。"); return; }
        lastNpcServiceRequest = identity; lastNpcServiceResult = null;
        if (request.Materials.Length > 16 || request.Service != PanelType.Refine && request.Materials.Length != 0)
        { Reject("此服务不能使用这些升级材料。"); return; }
        var page = request.Service switch {
            PanelType.Repair => NPCScript.RepairKey, PanelType.SpecialRepair => NPCScript.SRepairKey,
            PanelType.Refine => NPCScript.RefineKey, PanelType.CheckRefine => NPCScript.RefineCheckKey,
            PanelType.Disassemble => NPCScript.DisassembleKey, PanelType.Downgrade => NPCScript.DowngradeKey,
            PanelType.Reset => NPCScript.ResetKey, PanelType.ReplaceWedRing => NPCScript.ReplaceWedRingKey,
            PanelType.Awakening => NPCScript.AwakeningKey, _ => null };
        if (page == null || request.NpcID != NPCObjectID || !IsAtNPC(page) || TradePartner != null || ItemRentalPartner != null || Fishing ||
            !Info.Inventory.Any(item => item?.UniqueID == request.UniqueID) ||
            (request.Service == PanelType.Awakening ? request.AwakeType is < AwakeType.DC or > AwakeType.HPMP : request.AwakeType != AwakeType.None))
        { Reject("当前服务、物品或NPC会话已失效，请重新对话。"); return; }
        switch (request.Service)
        {
            case PanelType.Repair: RepairItem(request.UniqueID, false); break;
            case PanelType.SpecialRepair: RepairItem(request.UniqueID, true); break;
            case PanelType.Refine: reply.Message = RefineServiceItem(request.UniqueID, request.Materials); break;
            case PanelType.CheckRefine: CheckRefine(request.UniqueID); break;
            case PanelType.Disassemble: DisassembleItem(request.UniqueID); break;
            case PanelType.Downgrade: DowngradeAwakening(request.UniqueID); break;
            case PanelType.Reset: ResetAddedItem(request.UniqueID); break;
            case PanelType.ReplaceWedRing: ReplaceWeddingRing(request.UniqueID); break;
            case PanelType.Awakening: Awakening(request.UniqueID, request.AwakeType); break;
        }
        lastNpcServiceResult = reply; Enqueue(reply);
    }

    private string RefineServiceItem(ulong id, ulong[] materials)
    {
        if (Info.CurrentRefine != null || Info.Refine.Any(item => item != null)) return "已有装备或材料正在升级，请先取回。";
        if (materials.Distinct().Count() != materials.Length || materials.Contains(id)) return "升级材料重复或包含目标装备。";
        var sources = new List<(UserItem[] Bag, int Slot, UserItem Item)>();
        foreach (var material in materials)
        {
            var bag = Info.Inventory.Any(item => item?.UniqueID == material) ? Info.Inventory : Info.QuestInventory;
            var slot = Array.FindIndex(bag, item => item?.UniqueID == material);
            if (slot < 0 || bag[slot].Count == 0) return "升级材料已变化，请重新拖入。";
            var item = bag[slot];
            if (item.Info.Type == ItemType.Weapon || item.Info.Bind.HasFlag(BindMode.DontUpgrade) || item.SoulBoundId >= 0 && item.SoulBoundId != Info.Index ||
                item.SealedInfo != null || item.ExpireInfo != null || item.RentalInformation != null && item.RentalInformation.BindingFlags != BindMode.None)
                return "材料不能参与升级，请检查类型、绑定、期限和租赁限制。";
            sources.Add((bag, slot, item));
        }
        // 材料只在确认后的同一游戏线程调用中交给原公式，拒绝时不提前移走资产。
        try
        {
            for (var i = 0; i < sources.Count; i++) { Info.Refine[i] = sources[i].Item.Clone(); Info.Refine[i].Count = 1; }
            if (!TryRefineItem(id)) return "升级未执行，请检查装备、金币和NPC条件。";
            foreach (var source in sources)
            {
                if (--source.Item.Count == 0) source.Bag[source.Slot] = null;
                Enqueue(new S.DeleteItem { UniqueID = source.Item.UniqueID, Count = 1 });
            }
            RefreshBagWeight(); return "";
        }
        finally { Array.Clear(Info.Refine); }
    }

}
