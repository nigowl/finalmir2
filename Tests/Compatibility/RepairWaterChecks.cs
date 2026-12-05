using Crystal.Native;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

internal static class RepairWaterChecks
{
    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet packet) => Packets.Add(packet);
        public override void ReceiveChat(string text, ChatType type) => Packets.Add(new S.Chat { Message = text, Type = type });
    }
    public static void Run(Action<bool, string> check)
    {
        var account = new AccountInfo();
        var player = new Player { Info = new CharacterInfo { Index = 18, Level = 40, AccountInfo = account }, Account = account,
            CurrentMap = new Map(new MapInfo()), ItemFailureReasons = true, Stats = new Stats() };
        player.Info.Mount = new MountInfo(player); player.Report = new Reporting(player);
        var water = new UserItem(new ItemInfo { Index = 98001, Name = RepairWater.Name, Type = ItemType.Scroll, Shape = RepairWater.Shape,
            StackSize = 999, Price = RepairWater.Price, ToolTip = RepairWater.Description }) { UniqueID = 98001, Count = 3 };
        player.Info.Inventory[0] = water;
        UserItem Gear(ItemType type, ulong id, BindMode bind = BindMode.None) => new(new ItemInfo { Index = (int)id, Name = "修理回归装备", Type = type, Durability = 7000, Bind = bind })
            { UniqueID = id, CurrentDura = 0, MaxDura = 6000 };
        player.Info.Equipment[0] = Gear(ItemType.Weapon, 98002); player.Info.Equipment[1] = Gear(ItemType.Armour, 98003);
        player.Info.Equipment[5] = Gear(ItemType.Bracelet, 98004); player.Info.Equipment[6] = Gear(ItemType.Bracelet, 98005, BindMode.NoSRepair);
        player.Info.Equipment[7] = Gear(ItemType.Ring, 98006, BindMode.DontRepair); player.Info.Equipment[13] = Gear(ItemType.Mount, 98007);
        player.UseItem(water.UniqueID);
        check(water.Count == 2 && player.Packets.Last() is S.UseItem { Success: true }, "全身修理没有只消耗一瓶或缺成功回执");
        check(new[] {0,1,5}.All(slot => player.Info.Equipment[slot].CurrentDura == 6000 && player.Info.Equipment[slot].MaxDura == 6000), "全身修理漏掉武器/衣服/首饰或更改耐久上限");
        check(new[] {6,7,13}.All(slot => player.Info.Equipment[slot].CurrentDura == 0), "修复神水绕过禁修标志或恢复坐骑忠诚");
        check(player.Packets.OfType<S.ItemRepaired>().Count() == 3, "全身修理没有逐件发送原耐久更新包");
        player.Packets.Clear(); player.UseItem(water.UniqueID);
        check(water.Count == 2 && player.Packets.Last() is S.UseItem { Success: false } && player.Packets.OfType<S.ItemActionFailure>().Single().Reason.Contains("禁止"), "只有禁修装备受损时仍扣神水或没有具体提示");
        player.Info.Equipment[6] = player.Info.Equipment[7] = null;
        player.Packets.Clear(); player.UseItem(water.UniqueID);
        check(water.Count == 2 && player.Packets.OfType<S.ItemActionFailure>().Single().Reason.Contains("耐久已满"), "全耐久时浪费修复神水");
        player.Info.Equipment[0].CurrentDura = 1; player.Dead = true; player.Packets.Clear(); player.UseItem(water.UniqueID);
        check(water.Count == 2 && player.Info.Equipment[0].CurrentDura == 1, "死亡仍使用修复神水"); player.Dead = false;
        var collision = new ItemInfo { Name = "已有自定义卷轴", Type = ItemType.Scroll, Shape = RepairWater.Shape };
        Envir.Main.ItemInfoList.Add(collision);
        try
        {
            var refused = false;
            try { new Server.ConsoleHost.WorldDefinitions(null!, null!).PrepareRepairWater(null!); }
            catch (InvalidDataException) { refused = true; }
            check(refused && Envir.Main.ItemInfoList.Contains(collision), "神水安装覆盖已有同功能编号的自定义物品");
        }
        finally { Envir.Main.ItemInfoList.Remove(collision); }
        check(ItemPresentation.CanQuickUse(water) && RepairWater.IsItem(water.Info) && water.Info.StackSize == 999, "神水没有沿普通使用/堆叠规则");
    }
}
