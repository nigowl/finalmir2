namespace Crystal.Native;

public static class ClientAutoEquip
{
    public static (UserItem Item, int Slot)? Next(GameState state, ISet<ulong> excluded, bool hero = false)
    {
        if (state.User == null || state.Me?.Dead != false || state.Trading) return null;
        (UserItem Item, int Slot)? best = null;
        foreach (var item in state.User.Inventory)
        {
            if (item?.Info == null || excluded.Contains(item.UniqueID)) continue;
            foreach (var slot in ItemPresentation.Slots(item.Info.Type))
            {
                if (!IsUpgrade(state, item, slot, hero)) continue;
                if (best == null || item.Info.Type == best.Value.Item.Info.Type && Better(item, best.Value.Item)) best = (item, slot);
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
            !info.RequiredClass.HasFlag((RequiredClass)(1 << (int)user.Class)) || item.MaxDura > 0 && item.CurrentDura == 0 ||
            item.ExpireInfo != null && item.ExpireInfo.ExpiryDate.ToUniversalTime() <= DateTime.UtcNow || item.RentalInformation != null ||
            !ItemPresentation.Requirements(item, state, hero, slot).All(requirement => requirement.Met)) return false;
        var worn = user.Equipment.ElementAtOrDefault(slot);
        // 特效和套装收益不在普通Stats中，不能用数值提升推断替换它们仍有收益。
        if (worn?.Info is { } current && (current.Unique != SpecialItemMode.None || current.Set != ItemSet.None ||
            EquipmentAppraisal.HasSpecialEffect(worn) || state.EquipmentSets.Sets.Any(set => set.Enabled && set.Items.Contains(current.Index)))) return false;
        return (worn == null || worn.Info?.Type == info.Type) && Better(item, worn);
    }

    private static bool Better(UserItem item, UserItem? worn)
    {
        var improved = false;
        foreach (var stat in Enum.GetValues<Stat>())
        {
            var value = item.GetTotal(stat); var before = worn?.GetTotal(stat) ?? 0;
            if (value < before) return false;
            improved |= value > before;
        }
        return improved;
    }
}
