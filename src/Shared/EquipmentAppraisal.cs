using System.Drawing;

public enum EquipmentGrade : byte { Legacy, Normal, Fine, Superior, Excellent, Supreme }
public enum EquipmentQualityAffix : byte { None, Scaled, Paralysis, Revival, Vampirism, Teleport }

public static class EquipmentAppraisal
{
    public const string Page = "[@APPRAISE]";
    public const short ScrollShape = 1000;
    public const uint ScrollPrice = 5000;
    public static bool IsScroll(ItemInfo info) => info?.Type == ItemType.Scroll && info.Shape == ScrollShape;
    public static bool Supports(ItemInfo info) => info != null && !info.IsFishingRod && info.Type is
        ItemType.Weapon or ItemType.Armour or ItemType.Helmet or ItemType.Necklace or ItemType.Bracelet or ItemType.Ring or
        ItemType.Belt or ItemType.Boots or ItemType.Stone or ItemType.Mask;
    public static bool Pending(UserItem item) => item != null && Supports(item.Info) && item.EquipmentQuality != EquipmentGrade.Legacy && !item.Identified;
    public static EquipmentGrade Roll(int roll) => roll is < 0 or >= 10000 ? throw new ArgumentOutOfRangeException(nameof(roll)) :
        roll < 6500 ? EquipmentGrade.Normal : roll < 8800 ? EquipmentGrade.Fine : roll < 9700 ? EquipmentGrade.Superior : roll < 9950 ? EquipmentGrade.Excellent : EquipmentGrade.Supreme;
    public static string Name(UserItem item) => Pending(item) ? "未鉴定" : item.EquipmentQuality switch
    { EquipmentGrade.Fine => "良品", EquipmentGrade.Superior => "上品", EquipmentGrade.Excellent => "精品", EquipmentGrade.Supreme => "极品", _ => "普通" };
    public static Color Colour(UserItem item) => Pending(item) ? Color.Silver : item.EquipmentQuality switch
    { EquipmentGrade.Fine => Color.FromArgb(106, 193, 102), EquipmentGrade.Superior => Color.FromArgb(93, 162, 225),
        EquipmentGrade.Excellent => Color.FromArgb(218, 83, 67), EquipmentGrade.Supreme => Color.FromArgb(238, 151, 55), _ => Color.White };
    public static bool CanIdentify(UserItem item) => Pending(item) && !Bonuses(item).Values.Any(pair =>
        (long)item.AddedStats[pair.Key] + pair.Value > int.MaxValue ||
        (long)item.Info.Stats[pair.Key] + item.AddedStats[pair.Key] + pair.Value > int.MaxValue);
    public static uint Price(UserItem item) => (uint)Math.Clamp(item.Info.Price / 10, 100, 50000);
    public static bool HasSpecialEffect(UserItem item) => item != null && item.EquipmentQuality == EquipmentGrade.Supreme &&
        item.Info?.Type == ItemType.Weapon && item.QualityAffix is >= EquipmentQualityAffix.Paralysis and <= EquipmentQualityAffix.Teleport;
    public static SpecialItemMode SpecialMode(UserItem item) => item?.Identified != true || !HasSpecialEffect(item) ? SpecialItemMode.None : item.QualityAffix switch
    {
        EquipmentQualityAffix.Paralysis => SpecialItemMode.Paralize,
        EquipmentQualityAffix.Revival => SpecialItemMode.Revival,
        EquipmentQualityAffix.Teleport => SpecialItemMode.Teleport,
        _ => SpecialItemMode.None
    };
    public static string SpecialText(UserItem item) => item?.Identified != true || !HasSpecialEffect(item) ? "" : item.QualityAffix switch
    {
        EquipmentQualityAffix.Paralysis => "麻痹",
        EquipmentQualityAffix.Revival => "复活",
        EquipmentQualityAffix.Vampirism => $"吸血 {item.GetTotal(Stat.HPDrainRatePercent)}%",
        EquipmentQualityAffix.Teleport => "传送",
        _ => ""
    };
    public static Stats NonQualityAddedStats(UserItem item)
    {
        var remaining = new Stats(item?.AddedStats ?? new Stats());
        if (item?.Identified != true || !Supports(item.Info) || item.EquipmentQuality == EquipmentGrade.Legacy) return remaining;
        foreach (var pair in Bonuses(item).Values)
        {
            if (remaining[pair.Key] < pair.Value) return new Stats(item.AddedStats);
            remaining[pair.Key] -= pair.Value;
        }
        return remaining;
    }
    public static Stats Bonuses(UserItem item)
    {
        var percent = item.EquipmentQuality switch { EquipmentGrade.Fine => 5, EquipmentGrade.Superior => 10, EquipmentGrade.Excellent => 15, EquipmentGrade.Supreme => 25, _ => 0 };
        var minimum = item.QualityAffix == EquipmentQualityAffix.None ? 1 : item.EquipmentQuality switch
        { EquipmentGrade.Fine => 1, EquipmentGrade.Superior => 2, EquipmentGrade.Excellent => 3, EquipmentGrade.Supreme => 4, _ => 0 };
        var stats = new Stats();
        if (percent == 0) return stats;
        foreach (var stat in new[] { Stat.MinAC, Stat.MaxAC, Stat.MinMAC, Stat.MaxMAC, Stat.MinDC, Stat.MaxDC,
            Stat.MinMC, Stat.MaxMC, Stat.MinSC, Stat.MaxSC, Stat.HP, Stat.MP })
            if (item.Info.Stats[stat] > 0) stats[stat] = (int)Math.Min(int.MaxValue, Math.Max(minimum, ((long)item.Info.Stats[stat] * percent + 99) / 100));
        if (item.EquipmentQuality == EquipmentGrade.Supreme && item.Info.Type == ItemType.Weapon && item.QualityAffix == EquipmentQualityAffix.Vampirism)
            stats[Stat.HPDrainRatePercent] = 5;
        return stats;
    }
}

namespace ServerPackets
{
    public sealed class EquipmentAppraisalResult : Packet
    {
        public override short Index => (short)ServerPacketIds.EquipmentAppraisalResult;
        public ulong UniqueID;
        public bool Success;
        public string Message = "";
        protected override void ReadPacket(BinaryReader reader)
        { UniqueID = reader.ReadUInt64(); Success = reader.ReadBoolean(); Message = reader.ReadString(); }
        protected override void WritePacket(BinaryWriter writer)
        { writer.Write(UniqueID); writer.Write(Success); writer.Write(Message); }
    }
}
