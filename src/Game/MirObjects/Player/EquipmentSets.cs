namespace Server.MirObjects;

public partial class HumanObject
{
    private void RefreshConfiguredSetStats()
    {
        foreach (var set in Envir.EquipmentSets.Sets)
        foreach (var bonus in set.Bonuses)
            if (EquipmentSets.Active(set, bonus.Pieces, Info.Equipment))
            {
                Stats.Add(bonus.Stats);
                SpecialMode |= bonus.Effects;
            }
    }

    protected bool TryConfiguredSetRevival()
    {
        foreach (var set in Envir.EquipmentSets.Sets)
        {
            if (!set.Bonuses.Any(bonus => bonus.Effects.HasFlag(SpecialItemMode.Revival) && EquipmentSets.Active(set, bonus.Pieces, Info.Equipment))) continue;
            foreach (var slot in new[] { EquipmentSlot.RingL, EquipmentSlot.RingR })
            {
                var item = Info.Equipment[(int)slot];
                if (!EquipmentSets.Matches(set, item, slot) || item.CurrentDura < 1000) continue;
                SetHP(Stats[Stat.HP]);
                item.CurrentDura -= 1000;
                Enqueue(new ServerPackets.DuraChanged { UniqueID = item.UniqueID, CurrentDura = item.CurrentDura });
                RefreshStats();
                return true;
            }
        }
        return false;
    }
}

public partial class PlayerObject
{
    public bool EquipmentSetsEnabled { get; private set; }
    public void EnableEquipmentSets()
    {
        if (EquipmentSetsEnabled) return;
        EquipmentSetsEnabled = true;
        SendEquipmentSets();
    }
    public void SendEquipmentSets()
    {
        if (!EquipmentSetsEnabled) return;
        if (Connection != null)
            foreach (var id in Envir.EquipmentSets.Sets.SelectMany(set => set.Items).Distinct()) CheckItemInfo(Envir.GetItemInfo(id));
        Enqueue(new ServerPackets.EquipmentSetsChanged { Catalog = Envir.EquipmentSets });
    }
}
