using Godot;
using Crystal.Native;

public partial class Main
{
    private readonly Dictionary<(MirGridType Grid, uint Subject, ItemType Type), int> lastEquippedSlots = new();

    private void EquipmentSlotPacket(Packet packet)
    {
        if (packet is ServerPackets.UserInformation and not ServerPackets.HeroInformation or ServerPackets.LogOutSuccess or
            ServerPackets.ReturnToLogin or ServerPackets.Disconnect) lastEquippedSlots.Clear();
        if (packet is not ServerPackets.EquipItem { Success: true } equip || equip.Grid is not (MirGridType.Inventory or MirGridType.HeroInventory)) return;
        var subject = equip.Grid == MirGridType.HeroInventory ? State.Hero : State.User;
        if (subject?.Equipment.ElementAtOrDefault(equip.To) is { Info: { } info } item && item.UniqueID == equip.UniqueID)
            lastEquippedSlots[(equip.Grid, subject.RealId, info.Type)] = equip.To;
    }

    private void RefreshEquipmentStats(Stats stats)
    {
        if (!equipment.Visible || equipmentPage is not (1 or 2) || EquipmentSubject is not { } user) return;
        string Values(params Stat[] names) => string.Join('\n', names.Select(stat => $"{stat.ToLocalizedString()} {stats[stat]}"));
        if (equipmentPage == 1)
        {
            attributes.Text = $"生命 {user.HP}/{stats[Stat.HP]}\n" + Values(Stat.MinAC, Stat.MinMAC, Stat.MinDC, Stat.MinMC, Stat.MinSC,
                Stat.Accuracy, Stat.AttackSpeed, Stat.CriticalRate);
            attributesRight.Text = $"魔力 {user.MP}/{stats[Stat.MP]}\n" + Values(Stat.MaxAC, Stat.MaxMAC, Stat.MaxDC, Stat.MaxMC, Stat.MaxSC,
                Stat.Agility, Stat.Luck, Stat.CriticalDamage);
        }
        else
        {
            attributes.Text = $"共用背包 {State.InventoryWeight:0.##}/{State.CalculateStats()[Stat.BagWeight]}\n穿戴负重 {ItemPresentation.EquipmentWeight(user, false):0.##}/{stats[Stat.WearWeight]}\n手持负重 {ItemPresentation.EquipmentWeight(user, true):0.##}/{stats[Stat.HandWeight]}\n" +
                Values(Stat.MagicResist, Stat.PoisonResist, Stat.HealthRecovery);
            attributesRight.Text = Values(Stat.SpellRecovery, Stat.PoisonRecovery, Stat.Holy, Stat.Freezing, Stat.PoisonAttack);
        }
        var percent = user.MaxExperience > 0 ? Math.Clamp(user.Experience / (double)user.MaxExperience * 100, 0, 100) : 0;
        attributeExperience.Text = $"经验 {percent:0.##}%\n{user.Experience}/{user.MaxExperience}";
        foreach (var label in new[] { attributes, attributesRight, attributeExperience }) label.TooltipText = label.Text;
    }
}
