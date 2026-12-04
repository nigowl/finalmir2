namespace Server.MirObjects;

public partial class PlayerObject
{
    private long nextCompanionRecovery;
    private void ProcessCompanionRecovery()
    {
        if (Envir.Time < nextCompanionRecovery) return;
        nextCompanionRecovery = Envir.Time + 1000;
        if (Dead || CurrentMap == null || CurrentMap.Info.NoDrug || TradePartner != null || ItemRentalPartner != null) return;
        var petLevel = CreatureSummoned && !CurrentMap.Info.NoIntelligentCreatures ? PetCompanions.Level(SummonedCreatureType) : 0;
        var mount = Info.Equipment.ElementAtOrDefault((int)EquipmentSlot.Mount);
        var mountLevel = mount?.CurrentDura > 0 ? PetCompanions.MountLevel(mount.Info) : 0;
        var restored = PetCompanions.RecoveryPerSecond(petLevel) + PetCompanions.RecoveryPerSecond(mountLevel);
        if (restored == 0) return;
        var health = Health;
        ChangeHP(restored); ChangeMP(restored); BroadcastHealthDelta(health);
    }
}
