public static class EquipmentScoring
{
    // 比较修复后的公开属性，耐久只决定是否可穿，不能把损坏的好装备当作低档装备替换。
    public static double Value(UserItem item, MirClass role)
    {
        if (item?.Info == null) return 0;
        var pending = EquipmentAppraisal.Pending(item);
        double Score(UserItem part) => Enum.GetValues<Stat>().Sum(stat =>
            ((double)part.Info.Stats[stat] + (pending ? 0 : part.AddedStats[stat])) * Weight(stat, role));
        var score = Score(item);
        if (pending) return score;
        score += item.Awake.GetAC() * 4d + item.Awake.GetMAC() * 4d +
            item.Awake.GetDC() * Weight(Stat.MaxDC, role) * 2 + item.Awake.GetMC() * Weight(Stat.MaxMC, role) * 2 +
            item.Awake.GetSC() * Weight(Stat.MaxSC, role) * 2 + item.Awake.GetHPMP() * (Weight(Stat.HP, role) + Weight(Stat.MP, role));
        foreach (var socket in item.Slots)
            if (socket?.Info != null && (socket.Info.Durability == 0 || socket.CurrentDura > 0)) score += Score(socket);
        return score;
    }

    public static bool Matches(ItemInfo item, MirClass role) =>
        Enum.IsDefined(role) && EquipmentRoles.AutomationClass(item).HasFlag((RequiredClass)(1 << (int)role));

    public static bool Unscored(UserItem item) => item?.Info is not { } info || info.ClassBased || info.LevelBased ||
        info.IsFishingRod || info.CanMine || info.Stats.Values.Keys.Concat(item.AddedStats.Values.Keys).Any(stat => !Known(stat) && item.GetTotal(stat) != 0) ||
        item.Slots.Any(socket => socket?.Info != null && (socket.Info.Unique != SpecialItemMode.None || Unscored(socket)));

    public static bool Protected(UserItem item) => item != null &&
        (item.Info is not { } info || info.Unique != SpecialItemMode.None || info.Set != ItemSet.None || info.CanFastRun || EquipmentAppraisal.HasSpecialEffect(item) || Unscored(item));

    public static bool Better(UserItem item, UserItem worn, MirClass role) => Matches(item.Info, role) && !Unscored(item) &&
        !Protected(worn) && Value(item, role) > Value(worn, role);

    private static bool Known(Stat stat) => stat is >= Stat.MinAC and <= Stat.PoisonAttack or
        >= Stat.MagicResist and <= Stat.CriticalDamage or >= Stat.MaxACRatePercent and <= Stat.HPDrainRatePercent or
        Stat.ExpRatePercent or Stat.ItemDropRatePercent or Stat.GoldDropRatePercent or Stat.MineRatePercent or
        Stat.GemRatePercent or Stat.FishRatePercent or Stat.CraftRatePercent or Stat.SkillGainMultiplier or
        Stat.AttackBonus or Stat.DamageReductionPercent or Stat.ManaPenaltyPercent or Stat.TeleportManaPenaltyPercent;

    private static double Weight(Stat stat, MirClass role)
    {
        var melee = role is MirClass.Warrior or MirClass.Assassin;
        var dc = melee ? 5d : role == MirClass.Archer ? 2.5 : role == MirClass.Taoist ? 1.25 : .5;
        var mc = role is MirClass.Wizard or MirClass.Archer ? 5d : 0;
        var sc = role == MirClass.Taoist ? 5d : 0;
        return stat switch
        {
            Stat.MinDC or Stat.MaxDC => dc,
            Stat.MinMC or Stat.MaxMC => mc,
            Stat.MinSC or Stat.MaxSC => sc,
            Stat.MinAC or Stat.MaxAC or Stat.MinMAC or Stat.MaxMAC => 2,
            Stat.HP => .2,
            Stat.MP => melee ? .01 : .05,
            Stat.Accuracy => melee || role == MirClass.Archer ? 3 : .5,
            Stat.Agility => 2,
            Stat.AttackSpeed => melee || role == MirClass.Archer ? 5 : 1,
            Stat.Luck => 4,
            Stat.CriticalRate => 3,
            Stat.CriticalDamage => 1,
            Stat.MagicResist or Stat.PoisonResist or Stat.PoisonRecovery => 1,
            Stat.HealthRecovery => 1,
            Stat.SpellRecovery => melee ? .1 : 1,
            Stat.Holy or Stat.Freezing or Stat.PoisonAttack or Stat.Reflect => 2,
            Stat.Strong => .5,
            Stat.BagWeight or Stat.HandWeight or Stat.WearWeight => .1,
            Stat.MaxDCRatePercent => dc / 2,
            Stat.MaxMCRatePercent => mc / 2,
            Stat.MaxSCRatePercent => sc / 2,
            Stat.MaxACRatePercent or Stat.MaxMACRatePercent => 1,
            Stat.HPRatePercent or Stat.HPDrainRatePercent or Stat.DamageReductionPercent => 3,
            Stat.MPRatePercent => melee ? .1 : 1,
            Stat.AttackSpeedRatePercent => melee || role == MirClass.Archer ? 1 : .2,
            Stat.AttackBonus => 10,
            Stat.ExpRatePercent or Stat.ItemDropRatePercent or Stat.GoldDropRatePercent => .25,
            Stat.MineRatePercent or Stat.GemRatePercent or Stat.FishRatePercent or Stat.CraftRatePercent => .1,
            Stat.SkillGainMultiplier => 2,
            Stat.ManaPenaltyPercent or Stat.TeleportManaPenaltyPercent => melee ? -.1 : -1,
            _ => 0
        };
    }
}
