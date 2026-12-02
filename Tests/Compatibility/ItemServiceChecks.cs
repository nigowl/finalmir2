using System.Runtime.CompilerServices;
using Server.MirEnvir;
using Server.MirDatabase;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

internal static class ItemServiceChecks
{
    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public bool ThrowRepair;
        public int RepairCalls;
        public override void Enqueue(Packet packet)
        {
            if (packet is S.RepairItem) { RepairCalls++; if (ThrowRepair) throw new InvalidOperationException("隔离原引擎异常"); }
            Packets.Add(packet);
        }
    }

    public static void Run(Action<bool, string> check)
    {
        var info = new ItemInfo { Index = 99101, Name = "批量鉴定检查剑", Type = ItemType.Weapon, Price = 10000,
            Durability = 10000, Stats = new Stats { [Stat.MinDC] = 3, [Stat.MaxDC] = 8 } };
        var account = new AccountInfo { Gold = 10000 };
        var player = new Player { Account = account, Info = new CharacterInfo { Index = 7, AccountInfo = account }, NPCObjectID = 10 };
        UserItem First() => player.Info.Inventory[6]; UserItem Second() => player.Info.Inventory[7];
        void Reset()
        {
            account.Gold = 10000; player.Packets.Clear();
            player.Info.Inventory[6] = new UserItem(info) { UniqueID = 11, EquipmentQuality = EquipmentGrade.Fine };
            player.Info.Inventory[7] = new UserItem(info) { UniqueID = 12, EquipmentQuality = EquipmentGrade.Supreme };
            player.Info.Inventory[8] = new UserItem(info) { UniqueID = 13, EquipmentQuality = EquipmentGrade.Supreme, SoulBoundId = 9 };
            EquipmentAppraiser.Show(player);
        }
        void Quote() => EquipmentAppraiser.TryCall(player, 10, EquipmentAppraiser.AllSelect);
        void Confirm() => EquipmentAppraiser.TryCall(player, 10, EquipmentAppraiser.AllConfirm);
        Reset(); Quote();
        check(player.NPCSpeech.Any(line => line.Contains("全部2件")) && player.NPCSpeech.Any(line => line.Contains("2,000")), "批量报价未过滤他人绑定装备或合计错误");
        First().CurrentDura--; Confirm();
        check(!First().Identified && !Second().Identified && account.Gold == 10000, "批量中一件变化后仍部分鉴定或扣款");
        Reset(); Quote(); account.Gold = 1999; Confirm();
        check(!First().Identified && !Second().Identified && account.Gold == 1999, "批量金币不足仍部分执行");
        Reset(); Quote(); player.Info.Inventory[7] = null; Confirm();
        check(!First().Identified && account.Gold == 10000, "批量装备离包仍部分执行");
        Reset(); Quote(); info.Stats[Stat.MaxDC]++; Confirm();
        check(!First().Identified && !Second().Identified && account.Gold == 10000, "物品定义变化没有使批量报价失效"); info.Stats[Stat.MaxDC]--;
        Reset(); Quote(); player.Packets.Clear(); Confirm();
        check(First().Identified && Second().Identified && !player.Info.Inventory[8].Identified && account.Gold == 8000, "批量鉴定范围、标志或扣款错误");
        check(player.Packets.OfType<S.RefreshItem>().Count() == 2 && player.Packets.OfType<S.EquipmentAppraisalResult>().Single() is { UniqueID: 0, Success: true }, "批量缺逐件刷新或明确的整批回执");
        Confirm(); check(account.Gold == 8000 && First().AddedStats[Stat.MaxDC] == 1, "批量确认重放重复扣款或叠加属性");
        Reset(); Second().AddedStats[Stat.MaxDC] = int.MaxValue; Quote(); Confirm();
        check(!First().Identified && !Second().Identified && account.Gold == 10000, "批量异常属性没有整批拒绝");
        Reset(); EquipmentAppraiser.TryCall(player, 10, "[@APPRAISESELECT_11]"); EquipmentAppraiser.TryCall(player, 10, "[@APPRAISECONFIRM_11]");
        check(First().Identified && !Second().Identified && account.Gold == 9000, "单件鉴定流程回归失败");
        VerifyRequests(player, check); VerifyRefine(check);
    }

    private static void AtNpc(Player player, string key)
    {
        var npc = (NPCObject)RuntimeHelpers.GetUninitializedObject(typeof(NPCObject)); npc.Info = new NPCInfo();
        var map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map)); map.Info = new MapInfo(); map.NPCs = [npc];
        player.CurrentMap = map; player.NPCObjectID = npc.ObjectID; player.NPCPage = new NPCPage(key);
    }

    private static void VerifyRefine(Action<bool, string> check)
    {
        var account = new AccountInfo { Gold = 100000 };
        var player = new Player { Account = account, Info = new CharacterInfo { Index = 1, AccountInfo = account } };
        var weapon = new UserItem(new ItemInfo { Type = ItemType.Weapon, Name = "升级检查剑", RequiredAmount = 1, Durability = 10000 }) { UniqueID = 21 };
        var ring = new UserItem(new ItemInfo { Type = ItemType.Ring, Name = "升级检查戒", Stats = new Stats { [Stat.MaxDC] = 1 } }) { UniqueID = 22, Count = 3 };
        var ore = new UserItem(new ItemInfo { Type = ItemType.Ore, Name = Server.Settings.RefineOreName }) { UniqueID = 23, Count = 3, CurrentDura = 10000 };
        player.Info.Inventory[6] = weapon; player.Info.Inventory[7] = ring; player.Info.QuestInventory[0] = ore;
        AtNpc(player, NPCScript.RefineKey);
        var request = new C.NpcItemService { RequestId = 1, NpcID = player.NPCObjectID, UniqueID = 21, Service = PanelType.Refine, Materials = [22, 22] };
        player.NpcItemService(request);
        check(player.Info.CurrentRefine == null && ring.Count == 3 && ore.Count == 3 && account.Gold == 100000, "重复升级材料未完整拒绝");
        request.RequestId++; request.Materials = [22, 999]; player.NpcItemService(request);
        check(player.Info.CurrentRefine == null && ring.Count == 3 && ore.Count == 3, "失效材料导致部分扣除");
        request.RequestId++; request.Materials = [22, 23]; weapon.Info.Bind = BindMode.DontUpgrade; player.NpcItemService(request);
        check(player.Info.CurrentRefine == null && ring.Count == 3 && ore.Count == 3 && player.Info.Refine.All(item => item == null), "原升级拒绝仍扣除或遗留克隆材料");
        weapon.Info.Bind = BindMode.None; var time = Server.Settings.RefineTime; Server.Settings.RefineTime = 1;
        try
        {
            request.RequestId++; player.NpcItemService(request);
            check(player.Info.CurrentRefine == weapon && player.Info.Inventory[6] == null && ring.Count == 2 && ore.Count == 2 && player.Info.Refine.All(item => item == null), "原公式未接收材料或没有逐格消耗1件");
            check(account.Gold == 100000 - PlayerObject.RefineCost(weapon) && player.Packets.OfType<S.DeleteItem>().Count() == 2, "升级材料/费用实际回执不匹配");
            player.NpcItemService(request); check(ring.Count == 2 && ore.Count == 2, "升级重放再次消耗材料");
        }
        finally { Server.Settings.RefineTime = time; }
        AtNpc(player, NPCScript.RepairKey); player.ThrowRepair = true;
        var broken = new C.NpcItemService { RequestId = 100, NpcID = player.NPCObjectID, UniqueID = 22, Service = PanelType.Repair };
        var failed = false; try { player.NpcItemService(broken); } catch (InvalidOperationException) { failed = true; }
        player.NpcItemService(broken);
        check(failed && player.RepairCalls == 3 && !player.Packets.OfType<S.NpcItemServiceResult>().Any(reply => reply.RequestId == 100), "异常被吞掉、重放再次执行或提前缓存完成回执");
    }

    private static void VerifyRequests(Player player, Action<bool, string> check)
    {
        var request = new C.NpcItemService { RequestId = 1, NpcID = 10, UniqueID = 11, Service = PanelType.Repair };
        var before = player.Account.Gold; player.Packets.Clear(); player.NpcItemService(request);
        var denied = player.Packets.OfType<S.NpcItemServiceResult>().Single();
        check(denied.RequestId == 1 && denied.UniqueID == 11 && denied.Message.Length > 0 && player.Account.Gold == before, "无真实NPC会话未拒绝或缺少对应完成回执");
        player.NpcItemService(request); check(player.Packets.OfType<S.NpcItemServiceResult>().Count() == 2 && player.Account.Gold == before, "完成回执重放执行了资产变更");
        request.UniqueID = 12; player.NpcItemService(request);
        check(player.Packets.OfType<S.NpcItemServiceResult>().Last().Message.Contains("过期") && player.Account.Gold == before, "同请求号更换物品未拒绝");
        var previous = Packet.IsServer;
        try
        {
            Packet.IsServer = true; var restored = (C.NpcItemService)Packet.ReceivePacket(request.GetPacketBytes().ToArray(), out var extra);
            check(restored.RequestId == request.RequestId && restored.UniqueID == request.UniqueID && restored.NpcID == 10 && restored.Service == PanelType.Repair && restored.Materials.Length == 0 && extra.Length == 0, "单件服务请求原TCP往返错误");
            request.Materials = [22, 23]; request.Service = PanelType.Refine;
            restored = (C.NpcItemService)Packet.ReceivePacket(request.GetPacketBytes().ToArray(), out extra);
            check(restored.Materials.SequenceEqual(new ulong[] { 22, 23 }), "升级材料编号原TCP往返错误");
            request.Materials = []; var malformed = request.GetPacketBytes().ToArray(); malformed[^1] = 17;
            var bounded = false; try { Packet.ReceivePacket(malformed, out _); } catch (InvalidDataException) { bounded = true; }
            check(bounded, "超量升级材料未在反序列化边界拒绝");
            Packet.IsServer = false; var reply = (S.NpcItemServiceResult)Packet.ReceivePacket(denied.GetPacketBytes().ToArray(), out extra);
            check(reply.RequestId == denied.RequestId && reply.UniqueID == denied.UniqueID && reply.Message == denied.Message && extra.Length == 0, "单件服务完成回执原TCP往返错误");
        }
        finally { Packet.IsServer = previous; }
    }
}
