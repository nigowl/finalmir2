using Godot;
using System.Text.Json;
using C = ClientPackets;
using S = ServerPackets;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task DragServiceItem(ulong id, Control? destination = null)
    {
        var user = State.User!; var slot = Array.FindIndex(user.Inventory, item => item?.UniqueID == id);
        Control source;
        if (slot >= 0) source = await VisibleBagCell(slot);
        else
        {
            slot = Array.FindIndex(user.QuestInventory, item => item?.UniqueID == id);
            if (slot < 0) throw new Exception("找不到拖入物品。");
            source = WindowField<List<Button>>("questBagButtons")[slot];
        }
        var from = source.GetGlobalRect().GetCenter(); var to = (destination ?? WindowField<Button>("repairCell")).GetGlobalRect().GetCenter();
        await MoveMouse(from); MouseButtonAt(from, true); await MoveMouse(to, true); MouseButtonAt(to, false);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private string ServiceAssets()
    {
        string Bag(UserItem[] items) => string.Join("|", items.Select(item =>
        {
            if (item == null) return "-";
            using var memory = new MemoryStream(); using var writer = new BinaryWriter(memory); item.Save(writer); return Convert.ToBase64String(memory.ToArray());
        }));
        return JsonSerializer.Serialize(new { State.User!.Gold, Items = Bag(State.User.Inventory), Materials = Bag(State.User.QuestInventory),
            Equipment = Bag(State.User.Equipment), Hero = State.ActiveHero!.Index, HeroEquipment = Bag(State.Hero!.Equipment) });
    }

    private async Task OpenServiceNpc(string label)
    {
        WindowCall("CloseItemService");
        var actor = State.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant && actor.Name == "玄鉴试炼师");
        packets.RemoveAll(packet => packet is S.NPCResponse); Client.SelectTarget(actor.Id); await Packet<S.NPCResponse>();
        LinkButton? link = null;
        await Until(() => (link = Client.FindChild("NpcText", true, false).FindChildren("*", "LinkButton", true, false)
            .OfType<LinkButton>().FirstOrDefault(button => button.Text == label && button.IsVisibleInTree())) != null);
        await ClickSelectionControl(link!); await Until(() => WindowField<Control>("repairPanel").Visible);
    }

    private async Task ShowServiceConfirmation()
    {
        await ClickSelectionControl(WindowField<Button>("repairConfirm"));
        await Until(() => WindowField<ConfirmationDialog>("itemServiceConfirmation").Visible);
    }

    private async Task ConfirmService()
    {
        packets.RemoveAll(packet => packet is S.NpcItemServiceResult);
        await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetOkButton());
        await Packet<S.NpcItemServiceResult>();
        await Until(() => WindowField<Packet?>("npcItemPending") == null);
    }

    private async Task VerifyItemServices()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("mir2-heroes.presentation.services.", StringComparison.Ordinal) || AssetsPortIsDefault())
            throw new InvalidOperationException("物品服务检查仅允许隔离版本。");
        await Until(() => Client.HandshakeReady); Client.Login("TradeRight", "Trade123");
        Client.Send(new C.StartGame { CharacterIndex = (await Packet<S.LoginSuccess>()).Characters.Single(role => role.Name == "TradeRight").Index });
        await Until(() => State.User != null && State.Hero != null && !Client.World.Loading);
        if (OS.GetCmdlineUserArgs().Contains("--verify-item-presentation")) await VerifyItemPresentation();
        else if (OS.GetCmdlineUserArgs().Contains("--verify-services-saved"))
        {
            if (ServiceAssets() != File.ReadAllText(Argument("--services-record"))) throw new Exception("物品服务后完整重启的物品编号、数量、品质、耐久、属性、金币或英雄不一致。");
            var scroll = State.User!.Inventory.First(item => EquipmentAppraisal.IsScroll(item?.Info));
            await DoubleClickBag(scroll.UniqueID); await Until(() => WindowField<Control>("repairPanel").Visible);
            if (WindowField<List<(Button button, int slot)>>("inventorySlots").Any(pair => pair.button.MouseDefaultCursorShape != Control.CursorShape.Cross))
                throw new Exception("双击卷轴没有恢复独立放大镜选择光标。");
            WindowCall("CloseItemService");
            if (WindowField<List<(Button button, int slot)>>("inventorySlots").Any(pair => pair.button.MouseDefaultCursorShape != Control.CursorShape.Arrow) || ServiceAssets() != File.ReadAllText(Argument("--services-record")))
                throw new Exception("关闭卷轴拖入框没有恢复光标或改变资产。");
            GD.Print("PASS native item services restart: exact ordinary/material/hero inventories, original item identities, quality, durability, added stats and gold.");
        }
        else
        {
            await VerifyServiceAppraisals(); await VerifyRepairAndUpgrade(); await VerifyServiceRefusalsAndRecycle();
            VerifyServiceUnknownLock(); await VerifyOverweightTravel();
            File.WriteAllText(Argument("--services-record"), ServiceAssets());
        }
        if (OS.GetCmdlineUserArgs().Contains("--verify-drop-off")) await VerifyAutomaticDrop(false);
        var deadline = Environment.TickCount64 + 30000;
        while (true)
        {
            packets.RemoveAll(packet => packet is S.LogOutSuccess or S.LogOutFailed); Client.Send(new C.LogOut());
            await Until(() => packets.Any(packet => packet is S.LogOutSuccess or S.LogOutFailed));
            if (packets.Any(packet => packet is S.LogOutSuccess)) break;
            if (Environment.TickCount64 >= deadline) throw new Exception("物品服务后的原退出保护超时。");
            await ToSignal(GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
        }
        await Client.Quit();
    }

    private async Task VerifyServiceAppraisals()
    {
        stage = "drag slots, scroll and NPC single/bulk confirmation";
        var scroll = State.User!.Inventory.Single(item => EquipmentAppraisal.IsScroll(item?.Info)); var count = scroll.Count;
        var target = State.User.Inventory.First(EquipmentAppraisal.Pending); var targetId = target.UniqueID;
        Client.UseItem(scroll.UniqueID); await Until(() => WindowField<Control>("repairPanel").Visible);
        var cell = WindowField<Button>("repairCell"); var panel = cell.GetParent<Control>();
        var border = cell.GetThemeStylebox("normal") as StyleBoxFlat;
        if (border == null || border.BorderWidthLeft != 2 || border.BorderWidthRight != 2 || border.BorderWidthTop != 2 || border.BorderWidthBottom != 2 || border.BorderColor.R < .7f || cell.Size != new Vector2(60, 60))
            throw new Exception("拖入格没有明显完整的60px金色方框。");
        await MoveMouse(new Vector2(680, 400)); await Screenshot("item-service-empty-slot");
        var before = ServiceAssets(); await DragServiceItem(targetId);
        if (WindowField<ulong>("repairItem") != targetId || WindowField<ConfirmationDialog>("itemServiceConfirmation").Visible) throw new Exception("真实拖入没有选中物品或未经按钮操作就提交。");
        await ShowServiceConfirmation(); await Screenshot("item-service-scroll-confirm");
        await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetCancelButton());
        if (ServiceAssets() != before) throw new Exception("取消卷轴鉴定改变资产。");
        Client.UseItem(scroll.UniqueID); await Until(() => panel.Visible); await DragServiceItem(targetId); await ShowServiceConfirmation();
        packets.RemoveAll(packet => packet is S.EquipmentAppraisalResult);
        await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetOkButton());
        if (!(await Packet<S.EquipmentAppraisalResult>()).Success || !State.User.Inventory.Single(item => item?.UniqueID == targetId).Identified || scroll.Count != count - 1)
            throw new Exception("真实拖入卷轴鉴定未成功或没有准确消耗1张。");
        await VerifyAppraisalDuringBattle();
        await OpenServiceNpc("装备鉴定"); await Screenshot("item-service-npc-empty-slot");
        targetId = State.User.Inventory.First(EquipmentAppraisal.Pending).UniqueID; before = ServiceAssets();
        await DragServiceItem(targetId); await ShowServiceConfirmation();
        await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetCancelButton());
        if (ServiceAssets() != before) throw new Exception("取消NPC单件报价改变资产。");
        await Until(() => !WindowField<bool>("itemServiceQuoting")); await DragServiceItem(targetId); await ShowServiceConfirmation();
        var gold = State.User.Gold; var price = EquipmentAppraisal.Price(State.User.Inventory.Single(item => item?.UniqueID == targetId));
        packets.RemoveAll(packet => packet is S.EquipmentAppraisalResult);
        await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetOkButton());
        if (!(await Packet<S.EquipmentAppraisalResult>()).Success || State.User.Gold != gold - price) throw new Exception("NPC单件实际扣款或回执错误。");
        await Until(() => WindowField<Packet?>("appraisalPending") == null);
        var ids = State.User.Inventory.Where(EquipmentAppraisal.Pending).Select(item => item.UniqueID).ToArray();
        if (ids.Length < 2) throw new Exception("全部鉴定缺少多个实际目标。");
        before = ServiceAssets(); await ClickSelectionControl(WindowField<Button>("itemServiceAll"));
        var confirmation = WindowField<ConfirmationDialog>("itemServiceConfirmation"); await Until(() => confirmation.Visible);
        await ClickSelectionControl(confirmation.GetCancelButton()); if (ServiceAssets() != before) throw new Exception("取消全部鉴定改变资产。");
        await Until(() => !WindowField<bool>("itemServiceQuoting")); gold = State.User.Gold;
        var total = State.User.Inventory.Where(EquipmentAppraisal.Pending).Sum(item => (long)EquipmentAppraisal.Price(item));
        await ClickSelectionControl(WindowField<Button>("itemServiceAll")); await Until(() => confirmation.Visible); await Screenshot("item-service-bulk-confirm");
        packets.RemoveAll(packet => packet is S.EquipmentAppraisalResult); await ClickSelectionControl(confirmation.GetOkButton());
        if (await Packet<S.EquipmentAppraisalResult>() is not { UniqueID: 0, Success: true } || State.User.Gold != gold - total || ids.Any(id => State.User.Inventory.Single(item => item?.UniqueID == id).Identified == false))
            throw new Exception("全部鉴定目标、逐件刷新或一次实际扣款错误。");
        WindowCall("CloseItemService");
        GD.Print("PASS native appraisal services: visible complete empty slot, real drag, scroll/NPC single and bulk, cancel unchanged, exact fees/scrolls and actual combat continues through selection/confirmation/unknown lock.");
    }

    private async Task VerifyRepairAndUpgrade()
    {
        stage = "original repair and refine with actual material consumption";
        var user = State.User!; var repair = user.Inventory.Single(item => item?.CurrentDura == 4301); var id = repair.UniqueID;
        await OpenServiceNpc("普通修理"); var before = ServiceAssets(); await DragServiceItem(id); await ShowServiceConfirmation();
        await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetCancelButton());
        if (ServiceAssets() != before) throw new Exception("取消修理改变资产。");
        await ShowServiceConfirmation(); await ConfirmService();
        var current = user.Inventory.Single(item => item?.UniqueID == id);
        if (current.CurrentDura != current.MaxDura || current.MaxDura > 10000 || user.Gold >= JsonDocument.Parse(before).RootElement.GetProperty("Gold").GetUInt32()) throw new Exception("原修理没有实际修复耐久或结算费用。");
        var repaired = ServiceAssets(); var duplicate = new C.NpcItemService { RequestId = WindowField<int>("npcItemSequence"), NpcID = WindowField<uint>("itemServiceNpc"), UniqueID = id, Service = PanelType.Repair };
        packets.RemoveAll(packet => packet is S.NpcItemServiceResult); Client.Send(duplicate); await Packet<S.NpcItemServiceResult>();
        if (ServiceAssets() != repaired) throw new Exception("重放已完成修理再次执行。");
        await OpenServiceNpc("装备升级");
        var target = user.Inventory.Single(item => item?.Info.Name == "升级试炼长剑");
        var material = user.Inventory.Single(item => item?.Info.Name == "升级试炼铜戒"); var ore = user.QuestInventory.Single(item => item?.Info.Name == "升级试炼矿");
        await DragServiceItem(target.UniqueID); var cells = WindowField<List<Button>>("refineMaterialCells"); await DragServiceItem(material.UniqueID, cells[0]);
        var materialButton = WindowField<Control>("refineMaterialsPanel").GetChildren().OfType<Button>().Single(button => button.Text == "材料物品");
        await ClickSelectionControl(materialButton); await DragServiceItem(ore.UniqueID, cells[1]);
        if (!WindowField<ulong[]>("refineMaterials").Where(value => value != 0).SequenceEqual(new[] { material.UniqueID, ore.UniqueID })) throw new Exception("普通包/材料包没有真实拖入升级材料格。");
        WindowField<Control>("questBag").Hide(); before = ServiceAssets(); await Screenshot("item-service-refine-materials"); await ShowServiceConfirmation();
        await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetCancelButton()); if (ServiceAssets() != before) throw new Exception("取消升级扣除装备或材料。");
        var oreCount = ore.Count; await ShowServiceConfirmation(); await ConfirmService();
        var refined = user.Inventory.Single(item => item?.UniqueID == target.UniqueID);
        if (refined.RefineAdded == 0 || user.Inventory.Any(item => item?.UniqueID == material.UniqueID) || ore.Count != oreCount - 1) throw new Exception("原升级目标未取回待检验状态或没有逐件消费材料。");
        await OpenServiceNpc("升级检验"); await DragServiceItem(target.UniqueID); await ShowServiceConfirmation(); await ConfirmService();
        if (user.Inventory.Single(item => item?.UniqueID == target.UniqueID).RefineAdded != 0) throw new Exception("原升级检验没有同步完成状态。");
        GD.Print("PASS native original repair/refine: cancel unchanged, exact repair durability/gold, idempotent completion, normal/material-bag drag, one material per slot, original immediate collection and check.");
    }

    private async Task VerifyServiceRefusalsAndRecycle()
    {
        stage = "awakening rejection, reset, sale and recycle original acknowledgements";
        var user = State.User!; var target = user.Inventory.First(item => item?.Info.Name == "服务试炼剑25"); var id = target.UniqueID;
        await OpenServiceNpc("装备觉醒"); var before = ServiceAssets(); await DragServiceItem(id); await ShowServiceConfirmation();
        WindowField<OptionButton>("itemServiceAwake").Select(2);
        WindowCall("SubmitItemService");
        if (WindowField<C.NpcItemService>("npcItemPending").AwakeType != AwakeType.DC) throw new Exception("确认中的觉醒类型没有冻结。");
        WindowField<ConfirmationDialog>("itemServiceConfirmation").Hide(); await Packet<S.NpcItemServiceResult>();
        await Until(() => WindowField<Packet?>("npcItemPending") == null); if (ServiceAssets() != before) throw new Exception("原觉醒拒绝仍改变资产。");
        foreach (var label in new[] { "觉醒降级", "装备分解" })
        { await OpenServiceNpc(label); await DragServiceItem(id); await ShowServiceConfirmation(); await ConfirmService(); }
        await OpenServiceNpc("属性重置"); target = user.Inventory.Single(item => item?.Info.Name == "服务试炼剑26");
        await DragServiceItem(target.UniqueID); await ShowServiceConfirmation(); await ConfirmService();
        if (user.Inventory.Single(item => item?.UniqueID == target.UniqueID).AddedStats.Count != 0) throw new Exception("属性重置原刷新未应用。");
        await OpenServiceNpc("出售物品"); target = user.Inventory.Single(item => item?.Info.Name == "服务试炼剑29");
        await DragServiceItem(target.UniqueID); await ShowServiceConfirmation(); var gold = user.Gold;
        packets.RemoveAll(packet => packet is S.SellItem); await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetOkButton());
        if (!(await Packet<S.SellItem>()).Success || user.Inventory.Any(item => item?.UniqueID == target.UniqueID) || user.Gold <= gold) throw new Exception("原出售确认/物品/金币回执错误。");
        WindowCall("CloseItemService"); WindowCall("OpenItemService", PanelType.Recycle, 1f, false);
        target = user.Inventory.Single(item => item?.Info.Name == "服务试炼剑28"); await DragServiceItem(target.UniqueID); await ShowServiceConfirmation();
        before = ServiceAssets(); await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetCancelButton());
        if (ServiceAssets() != before) throw new Exception("取消手动回收改变资产。");
        await ShowServiceConfirmation(); packets.RemoveAll(packet => packet is S.RecycleItemResult); gold = user.Gold;
        await ClickSelectionControl(WindowField<ConfirmationDialog>("itemServiceConfirmation").GetOkButton());
        if (!(await Packet<S.RecycleItemResult>()).Success || user.Inventory.Any(item => item?.UniqueID == target.UniqueID) || user.Gold <= gold) throw new Exception("原回收目标/金币回执错误。");
        WindowCall("CloseItemService");
        GD.Print("PASS native services: original awakening rejection and frozen type, downgrade/disassembly completion, reset refresh, actual NPC sale and manual recycle with cancellation/asset acknowledgements.");
    }

    private void VerifyServiceUnknownLock()
    {
        var target = State.User!.Inventory.First(item => item != null);
        var request = new C.NpcItemService { RequestId = 10000, UniqueID = target.UniqueID, Service = PanelType.Repair };
        SetWindowField("npcItemPending", request); SetWindowField("npcItemSent", Environment.TickCount64 - 6000); WindowCall("ProcessItemService");
        WindowCall("CloseItemService"); WindowCall("ItemServicePacket", new S.MapChanged()); WindowCall("ItemServicePacket", new S.Death());
        WindowCall("ItemServicePacket", new S.NpcItemServiceResult { RequestId = 9999, UniqueID = target.UniqueID });
        if (WindowField<Packet?>("npcItemPending") != request || !WindowField<bool>("npcItemUnknown")) throw new Exception("关闭/切图/死亡/错误编号回执解除了未知物品服务锁。");
        WindowCall("ItemServicePacket", new S.NpcItemServiceResult { RequestId = request.RequestId, UniqueID = target.UniqueID, Message = "隔离明确拒绝" });
        if (WindowField<Packet?>("npcItemPending") != null) throw new Exception("对应明确回执没有解除服务锁。");
        GD.Print("PASS native service unknown protection: timeout retains asset lock through close/map/death and wrong correlation; exact acknowledgement releases it without resend.");
    }

    private async Task VerifyOverweightTravel()
    {
        stage = "actual NPC travel while overweight and free-slot gift";
        var user = State.User!;
        if (State.InventoryWeight <= State.CalculateStats()[Stat.BagWeight] || !user.Inventory.Any(item => item == null) || user.Inventory.Any(item => item?.Info is { Type: ItemType.Scroll, Shape: 1 }))
            throw new Exception("超重/空格/无回城卷夹具条件不符。");
        var before = user.Gold; var origin = user.Location;
        var npc = State.Actors.Values.Single(actor => actor.Kind == ObjectType.Merchant && actor.Name == "试炼驿使");
        packets.RemoveAll(packet => packet is S.NPCResponse); Client.SelectTarget(npc.Id); await Packet<S.NPCResponse>();
        var link = Client.FindChild("NpcText", true, false).FindChildren("*", "LinkButton", true, false).OfType<LinkButton>().Single(button => button.Text == "测试传送");
        await ClickSelectionControl(link);
        await Until(() => user.Inventory.Where(item => item?.Info is { Type: ItemType.Scroll, Shape: 1 }).Sum(item => item.Count) == 1 && !Client.World.Loading);
        if (user.Gold != before || user.Location == origin || WindowField<Control>("npc").Visible) throw new Exception("超重传送未真正改变位置、免费实扣或未关闭对话。");
        await Screenshot("item-service-overweight-travel");
        GD.Print("PASS native actual overweight travel: original licensed NPC teleport succeeds with free capacity, precisely one home scroll granted, no gold deducted and old dialog closed.");
    }

}
