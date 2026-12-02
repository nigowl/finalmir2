using System.Text.Json.Serialization;

public sealed record EquipmentSetCatalog
{
    [JsonRequired] public int Schema { get; set; } = 1;
    [JsonRequired] public EquipmentSetDefinition[] Sets { get; set; } = [];
}

public sealed record EquipmentSetDefinition
{
    [JsonRequired] public int Id { get; set; }
    [JsonRequired] public string Name { get; set; } = "";
    [JsonRequired] public bool Enabled { get; set; } = true;
    [JsonRequired] public int[] Items { get; set; } = [];
    [JsonRequired] public EquipmentSetBonus[] Bonuses { get; set; } = [];
}

public sealed record EquipmentSetBonus
{
    [JsonRequired] public int Pieces { get; set; } = 4;
    [JsonRequired] public Stats Stats { get; set; } = new();
    [JsonRequired] public SpecialItemMode Effects { get; set; }
}

public static class EquipmentSets
{
    public const int MaximumSets = 64, MaximumItems = 64;
    public static readonly EquipmentSlot[] Slots = [EquipmentSlot.BraceletL, EquipmentSlot.BraceletR,
        EquipmentSlot.RingL, EquipmentSlot.RingR, EquipmentSlot.Helmet, EquipmentSlot.Necklace, EquipmentSlot.Weapon];
    public static readonly Stat[] BasicStats = [Stat.MinAC, Stat.MaxAC, Stat.MinMAC, Stat.MaxMAC, Stat.MinDC, Stat.MaxDC,
        Stat.MinMC, Stat.MaxMC, Stat.MinSC, Stat.MaxSC, Stat.HP, Stat.MP, Stat.Accuracy, Stat.Agility, Stat.AttackSpeed,
        Stat.Luck, Stat.HPRatePercent, Stat.MPRatePercent, Stat.MaxACRatePercent, Stat.MaxMACRatePercent,
        Stat.MaxDCRatePercent, Stat.MaxMCRatePercent, Stat.MaxSCRatePercent];
    public static readonly SpecialItemMode[] Effects = [SpecialItemMode.Paralize, SpecialItemMode.Teleport,
        SpecialItemMode.Protection, SpecialItemMode.Revival, SpecialItemMode.ClearRing, SpecialItemMode.NoDuraLoss];
    public const SpecialItemMode AllowedEffects = SpecialItemMode.Paralize | SpecialItemMode.Teleport | SpecialItemMode.Protection |
        SpecialItemMode.Revival | SpecialItemMode.ClearRing | SpecialItemMode.NoDuraLoss;

    public static bool Supports(ItemInfo item) => item != null && !(item.Type == ItemType.Weapon && item.IsFishingRod) &&
        item.Type is ItemType.Weapon or ItemType.Helmet or ItemType.Necklace or ItemType.Bracelet or ItemType.Ring;

    public static ItemType Type(EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.BraceletL or EquipmentSlot.BraceletR => ItemType.Bracelet,
        EquipmentSlot.RingL or EquipmentSlot.RingR => ItemType.Ring,
        EquipmentSlot.Helmet => ItemType.Helmet, EquipmentSlot.Necklace => ItemType.Necklace, _ => ItemType.Weapon
    };

    public static bool Matches(EquipmentSetDefinition set, UserItem item, EquipmentSlot slot) =>
        item?.Info != null && Supports(item.Info) && item.UniqueID != 0 && item.Info.Type == Type(slot) && set.Items.Contains(item.ItemIndex) &&
        (item.Info.Durability == 0 || item.CurrentDura > 0) && (item.ExpireInfo == null || item.ExpireInfo.ExpiryDate > DateTime.Now);

    public static bool Active(EquipmentSetDefinition set, int pieces, UserItem[] equipment)
    {
        if (!set.Enabled || pieces is not (4 or 6 or 7) || equipment == null) return false;
        var ids = new HashSet<ulong>();
        foreach (var slot in Slots.Take(pieces))
        {
            var item = equipment.ElementAtOrDefault((int)slot);
            if (!Matches(set, item, slot) || !ids.Add(item.UniqueID)) return false;
        }
        return true;
    }

    public static string TierName(int pieces) => pieces == 7 ? "全套（7件）" : $"{pieces}件套";
    public static string EffectName(SpecialItemMode effect) => effect switch
    {
        SpecialItemMode.Paralize => "麻痹", SpecialItemMode.Teleport => "传送", SpecialItemMode.Protection => "护身",
        SpecialItemMode.Revival => "复活", SpecialItemMode.ClearRing => "隐身", SpecialItemMode.NoDuraLoss => "防磨损", _ => "未知效果"
    };
    public static string StatText(Stat stat, int value) => $"{stat.ToLocalizedString()} +{value}{(stat.ToString().EndsWith("Percent", StringComparison.Ordinal) ? "%" : "")}";
    public static string BonusText(EquipmentSetBonus bonus) => string.Join(" · ", bonus.Stats.Values.Select(pair => StatText(pair.Key, pair.Value))
        .Concat(Effects.Where(effect => bonus.Effects.HasFlag(effect)).Select(EffectName)));
}
