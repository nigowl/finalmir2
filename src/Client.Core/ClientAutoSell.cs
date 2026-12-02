namespace Crystal.Native;

public static class ClientAutoSell
{
    public static UserItem? Next(GameState state, ClientPreferences preferences, ISet<ulong> excluded)
    {
        if (!preferences.AutoSell || state.User == null || state.Me?.Dead != false || state.Trading) return null;
        return state.User.Inventory.Concat(state.User.QuestInventory).FirstOrDefault(item => item?.Info != null && item.Count > 0 && !excluded.Contains(item.UniqueID) && Allowed(state, preferences, item));
    }

    public static bool Allowed(GameState state, ClientPreferences preferences, UserItem item)
    {
        var info = item.Info;
        var explicitRule = info != null && preferences.TryItemRule(info, out var rule) && rule.HasFlag(ItemActions.Recycle);
        if (info == null || state.User == null || ItemRecycling.Rejection(item, allowUnidentified: explicitRule,
            protectAboveQuality: preferences.RecycleEquipmentQualityProtection ? preferences.RecycleEquipmentProtectAboveQuality : null).Length > 0) return false;
        var equipmentRule = EquipmentRule(state, preferences, item);
        if (!preferences.ForItem(info).HasFlag(ItemActions.Recycle) && !equipmentRule) return false;
        if (!equipmentRule && !preferences.TryItemRule(info, out _) && !preferences.SellWhitelist &&
            info.Type is not (ItemType.Meat or ItemType.Food or ItemType.CraftingMaterial or ItemType.Ore)) return false;
        // 客户端只有任务显示信息；存在任务物品引用的普通材料也保守保留。
        if (state.Quests.Values.Any(quest => quest.TaskList.Any(line => line.Contains(info.Name, StringComparison.Ordinal)))) return false;
        return true;
    }
    private static bool EquipmentRule(GameState state, ClientPreferences preferences, UserItem item)
    {
        var info = item.Info; var user = state.User!;
        if (!preferences.AutoSell || !info.IsEquipment ||
            info.Unique != SpecialItemMode.None || info.Set != ItemSet.None || EquipmentAppraisal.HasSpecialEffect(item) ||
            state.EquipmentSets.Sets.Any(set => set.Enabled && set.Items.Contains(info.Index))) return false;
        var heroClass = state.ActiveHero?.Class ?? (user.HasHero ? state.Hero?.Class : null);
        if (user.HasHero && !heroClass.HasValue) return false;
        bool Matches(MirClass role) => info.RequiredClass.HasFlag((RequiredClass)(1 << (int)role));
        var forUser = Matches(user.Class); var forHero = heroClass.HasValue && Matches(heroClass.Value);
        if (preferences.RecycleOtherClassEquipment && !forUser && !forHero) return true;
        if (!preferences.RecycleWeakerEquipment || !forUser && !forHero) return false;
        // 共用背包也服务当前英雄；双槽须两件都更好，未知或空槽不能证明是淘汰装备。
        return (!forUser || WeakerThanWorn(item, user.Equipment)) &&
            (!forHero || state.Hero != null && state.Hero.Class == heroClass && WeakerThanWorn(item, state.Hero.Equipment));
    }

    private static bool WeakerThanWorn(UserItem item, UserItem[] equipment)
    {
        var slots = ItemPresentation.Slots(item.Info.Type);
        return slots.Length > 0 && slots.All(slot =>
        {
            var worn = equipment.ElementAtOrDefault(slot);
            if (worn?.Info?.Type != item.Info.Type || worn.MaxDura > 0 && worn.CurrentDura == 0) return false;
            var lower = false;
            foreach (var stat in Enum.GetValues<Stat>())
            {
                var value = item.GetTotal(stat); var equipped = worn.GetTotal(stat);
                if (value > equipped) return false;
                lower |= value < equipped;
            }
            return lower;
        });
    }

}
