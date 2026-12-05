using Crystal.Native;
using S = ServerPackets;

internal static class ClientDurabilityChecks
{
    public static void Run(Action<bool, string> check)
    {
        var state = new GameState(); state.Apply(new S.UserInformation { ObjectID = 1, RealId = 1, HP = 100, Equipment = new UserItem[14], Inventory = [], QuestInventory = [] });
        var item = new UserItem(new ItemInfo { Name = "耐久回归手镯", Type = ItemType.Bracelet, Durability = 10000 }) { MaxDura = 10000, CurrentDura = 2100 };
        state.User!.Equipment[5] = item; var reminders = new ClientDurability();
        check(reminders.Next(state, 1000) == null, "耐久超过20%仍提示");
        item.CurrentDura = 2000;
        check(reminders.Next(state, 1000)?.Contains("耐久回归手镯") == true && ClientDurability.Low(item), "20%边界不提示");
        check(reminders.Next(state, 60999) == null && reminders.Next(state, 61000) != null, "耐久提示不是每分钟一次");
        item.CurrentDura = 0; check(reminders.Next(state, 121000) != null, "损坏装备停止提醒");
        item.CurrentDura = 10000; check(reminders.Next(state, 121001) == null, "修理后仍提醒旧装备");
        item.CurrentDura = 1000; check(reminders.Next(state, 121002) != null, "再次低耐久没有重新提醒");
        var colours = new List<string>();
        foreach (ushort dura in new ushort[] {10000, 7000, 4000, 1000, 0}) { item.CurrentDura = dura; colours.Add(ClientDurability.Colour(item)); }
        check(colours.Distinct().Count() == 5 && colours[0] == "70d990" && colours[^1] == "ff5555", "耐久没有从绿色逐级变红");
        item.Info.Type = ItemType.Mount; check(!ClientDurability.Low(item), "把坐骑忠诚当成损坏耐久提示"); item.Info.Type = ItemType.Bracelet;
        state.User.Equipment[5] = null;
        state.Apply(new S.ManageHeroes { CurrentHero = new() { Index = 2, Class = MirClass.Wizard } });
        var heroEquipment = new UserItem[14]; heroEquipment[5] = item;
        state.Apply(new S.HeroInformation { ObjectID = 10, HP = 100, Class = MirClass.Wizard, Equipment = heroEquipment, Inventory = [], QuestInventory = [] });
        state.Apply(new S.UpdateHeroSpawnState { State = HeroSpawnState.Summoned });
        check(reminders.Next(state, 181002)?.Contains("英雄：") == true, "漏掉当前英雄低耐久");
        state.Apply(new S.UpdateHeroSpawnState { State = HeroSpawnState.Unsummoned }); check(reminders.Next(state, 241002) == null, "未召唤英雄仍重复提醒");
        state.User.RealId = 3; state.User.Equipment[5] = item;
        check(reminders.Next(state, 241003) != null, "换角继承上一角色提醒冷却");
        state.User.Equipment[5] = null; check(reminders.Next(state, 301003) == null, "卸下后仍提示旧装备");
    }
}
