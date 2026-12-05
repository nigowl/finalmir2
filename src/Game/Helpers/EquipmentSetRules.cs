using System.Text.Json;
using System.Text.Json.Serialization;
using Server.MirEnvir;

namespace Server.Helpers;

public static class EquipmentSetRules
{
    public const string Snapshot = "settings/equipment-sets.json";

    public static EquipmentSetCatalog Load(Envir world)
    {
        if (!DatabaseStorage.Exists(Snapshot)) return new();
        using var stream = DatabaseStorage.OpenRead(Snapshot);
        var catalog = JsonSerializer.Deserialize<EquipmentSetCatalog>(stream, new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow });
        Validate(catalog, world);
        return catalog;
    }

    public static void Validate(EquipmentSetCatalog catalog, Envir world)
    {
        if (catalog?.Schema != 1) throw new InvalidDataException("不支持的套装配置格式，原数据已保留。");
        if (catalog.Sets == null || catalog.Sets.Length > EquipmentSets.MaximumSets) throw new InvalidDataException("最多配置64套套装。");
        var ids = new HashSet<int>(); var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var set in catalog.Sets)
        {
            if (set == null || set.Id <= 0 || !ids.Add(set.Id) || string.IsNullOrWhiteSpace(set.Name) || set.Name.Length > 32 ||
                set.Name != set.Name.Trim() || set.Name.Any(char.IsControl) || !names.Add(set.Name)) throw new InvalidDataException("套装编号或名称重复/无效，名称最多32字。");
            if (set.Items == null || set.Items.Length is < 2 or > EquipmentSets.MaximumItems || set.Items.Distinct().Count() != set.Items.Length)
                throw new InvalidDataException("套装须包含2–64种不重复装备。");
            var members = set.Items.Select(world.GetItemInfo).ToArray();
            if (members.Any(item => !EquipmentSets.Supports(item))) throw new InvalidDataException("套装成员必须是当前版本的头盔、项链、手镯或戒指（武器、衣服不计入）。");
            if (set.Bonuses == null || set.Bonuses.Length is < 1 or > 2) throw new InvalidDataException("套装须配置1–2档奖励。");
            var tiers = new HashSet<int>();
            foreach (var bonus in set.Bonuses)
            {
                if (bonus == null || bonus.Pieces is not (4 or 6) || !tiers.Add(bonus.Pieces)) throw new InvalidDataException("奖励档位只允许4件、6件，不能重复；旧7件配置请先离线执行 --equipment-art。");
                if (EquipmentSets.Slots.Take(bonus.Pieces).Any(slot => !members.Any(item => item.Type == EquipmentSets.Type(slot))))
                    throw new InvalidDataException($"「{set.Name}」缺少{EquipmentSets.TierName(bonus.Pieces)}需要的部位。");
                if ((bonus.Effects & ~EquipmentSets.AllowedEffects) != 0 || bonus.Stats?.Values == null || bonus.Stats.Values.Any(pair =>
                    (!EquipmentSets.BasicStats.Contains(pair.Key) && pair.Key != Stat.HPDrainRatePercent) || pair.Value < 0 || pair.Value > Limit(pair.Key)))
                    throw new InvalidDataException("套装属性或效果无效：生命/魔法最多10000，其余属性最多100，吸血最多20%。");
                if (bonus.Stats.Values.Count == 0 && bonus.Effects == SpecialItemMode.None) throw new InvalidDataException("每档须设置至少一项属性或效果。");
            }
        }
        // 原TCP单包为ushort长度，配置上限仍须以实际编码大小兜底。
        if (new ServerPackets.EquipmentSetsChanged { Catalog = catalog }.GetPacketBytes().Count() > 60_000)
            throw new InvalidDataException("套装配置超过同步容量，请减少成员或属性。");
    }

    public static int Limit(Stat stat) => stat is Stat.HP or Stat.MP ? 10000 : stat == Stat.HPDrainRatePercent ? 20 : 100;
}
