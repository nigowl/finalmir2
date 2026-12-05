namespace Crystal.Native;

public static class ClientAutoEquip
{
    public static (UserItem Item, int Slot)? Next(GameState state, ISet<ulong> excluded, bool hero = false)
    {
        if (state.User == null || state.Me?.Dead != false || state.Trading) return null;
        (UserItem Item, int Slot)? best = null;
        var user = hero ? state.Hero : state.User;
        if (user == null) return null;
        double bestGain = 0;
        foreach (var item in state.User.Inventory)
        {
            if (item?.Info == null || excluded.Contains(item.UniqueID)) continue;
            foreach (var slot in ItemPresentation.Slots(item.Info.Type).OrderBy(slot => user.Equipment.ElementAtOrDefault(slot) == null ? double.NegativeInfinity : EquipmentScoring.Value(user.Equipment[slot], user.Class)))
            {
                if (!IsUpgrade(state, item, slot, hero)) continue;
                var gain = EquipmentScoring.Value(item, user.Class) - EquipmentScoring.Value(user.Equipment.ElementAtOrDefault(slot), user.Class);
                if (best == null || gain > bestGain) { best = (item, slot); bestGain = gain; }
                break;
            }
        }
        return best;
    }

    public static bool IsUpgrade(GameState state, UserItem item, int slot, bool hero = false)
    {
        var user = hero ? state.Hero : state.User;
        if (user == null || hero && (state.HeroState != HeroSpawnState.Summoned || state.ActiveHero == null || user.HP <= 0) || item.Info is not { IsEquipment: true } info || item.Count != 1 ||
            info.Type is ItemType.Torch or ItemType.Amulet or ItemType.Mount || !ItemPresentation.Slots(info.Type).Contains(slot) ||
            !EquipmentScoring.Matches(info, user.Class) || info.Durability > 0 && item.CurrentDura == 0 || item.SealedInfo != null ||
            item.ExpireInfo != null && item.ExpireInfo.ExpiryDate.ToUniversalTime() <= DateTime.UtcNow || item.RentalInformation != null ||
            !ItemPresentation.Requirements(item, state, hero, slot).All(requirement => requirement.Met)) return false;
        var worn = user.Equipment.ElementAtOrDefault(slot);
        // 特效和套装收益不在普通Stats中，不能用数值提升推断替换它们仍有收益。
        if (worn?.Info is { } current && (current.Unique != SpecialItemMode.None || current.Set != ItemSet.None ||
            EquipmentAppraisal.HasSpecialEffect(worn) || state.EquipmentSets.Sets.Any(set => set.Enabled && set.Items.Contains(current.Index)))) return false;
        return (worn == null || worn.Info?.Type == info.Type) && EquipmentScoring.Better(item, worn, user.Class);
    }

}
