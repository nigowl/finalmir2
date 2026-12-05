using S = ServerPackets;

namespace Server.MirObjects;

public partial class HumanObject
{
    protected bool TryRepairAllEquipment(Action<string> rejection)
    {
        var damaged = Info.Equipment.Where(RepairWater.Supports).Where(item => item.CurrentDura < item.MaxDura).ToArray();
        var repairable = damaged.Where(item => (item.Info.Bind & (BindMode.DontRepair | BindMode.NoSRepair)) == 0).ToArray();
        if (repairable.Length == 0)
        {
            rejection(damaged.Length == 0 ? "全身装备耐久已满，或尚未穿戴可修理装备，未消耗修复神水。" :
                "受损装备均禁止修理或特殊修理，未消耗修复神水。");
            return false;
        }
        foreach (var item in repairable)
        {
            item.CurrentDura = item.MaxDura;
            item.DuraChanged = false;
            Enqueue(new S.ItemRepaired { UniqueID = item.UniqueID, CurrentDura = item.CurrentDura, MaxDura = item.MaxDura });
        }
        RefreshStats();
        ReceiveChat($"全身修理完成，共修复{repairable.Length}件装备。" +
            (damaged.Length > repairable.Length ? $"另有{damaged.Length - repairable.Length}件装备受修理限制，已保留原状。" : ""), ChatType.Hint);
        return true;
    }
}
