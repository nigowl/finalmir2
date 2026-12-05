namespace Crystal.Native;

public sealed record EquipmentSetLine(string Text, bool Active);

public static class EquipmentSetPresentation
{
    public static IEnumerable<EquipmentSetLine> Lines(UserItem item, EquipmentSetCatalog catalog, UserItem[] equipment, IReadOnlyDictionary<int, ItemInfo> items)
    {
        if (item?.Info == null || !EquipmentSets.Supports(item.Info)) yield break;
        foreach (var set in catalog.Sets.Where(set => set.Enabled && set.Items.Contains(item.ItemIndex)))
        {
            var maximum = set.Bonuses.Max(bonus => bonus.Pieces);
            var count = EquipmentSets.Slots.Take(maximum).Where(slot => EquipmentSets.Matches(set, equipment.ElementAtOrDefault((int)slot), slot))
                .Select(slot => equipment[(int)slot].UniqueID).Distinct().Count();
            yield return new($"{set.Name}（{count}/{maximum}）", true);
            foreach (var type in EquipmentSets.Slots.Take(maximum).Select(EquipmentSets.Type).Distinct())
            {
                var members = set.Items.Where(id => items.TryGetValue(id, out var info) && info.Type == type).Select(id => items[id].FriendlyName).Distinct();
                var names = string.Join(" / ", members);
                var slots = EquipmentSets.Slots.Take(maximum).Where(slot => EquipmentSets.Type(slot) == type);
                yield return new($"{type.ToLocalizedString()}{(type is ItemType.Bracelet or ItemType.Ring ? "×2" : "")}：{(names.Length > 0 ? names : "待加载")}",
                    slots.All(slot => EquipmentSets.Matches(set, equipment.ElementAtOrDefault((int)slot), slot)));
            }
            foreach (var bonus in set.Bonuses.OrderBy(bonus => bonus.Pieces))
            {
                var active = EquipmentSets.Active(set, bonus.Pieces, equipment);
                yield return new($"{EquipmentSets.TierName(bonus.Pieces)} · {(active ? "已激活" : "未激活")}\n{EquipmentSets.BonusText(bonus)}", active);
            }
            yield return new("各档奖励累加；损坏、过期装备不计套装。", false);
        }
    }
}
