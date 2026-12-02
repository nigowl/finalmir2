using Crystal.Native;
using System.Diagnostics;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

internal static class ItemRecycleChecks
{
    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet packet) => Packets.Add(packet);
    }

    public static void Run(Action<bool, string> check)
    {
        var preferences = new ClientPreferences { AutoSell = true };
        preferences.ItemRules["测试物品"] = ItemActions.Display | ItemActions.Recycle;
        check(preferences.ForItem("测试物品").HasFlag(ItemActions.Display) && !preferences.ForItem("测试物品").HasFlag(ItemActions.Pickup), "物品三列没有分别保存");
        var item = new UserItem(new ItemInfo { Name = "测试物品", Type = ItemType.Meat, Price = 100, StackSize = 100 }) { UniqueID = 7, Count = 10 };
        var player = new Player { Account = new AccountInfo { Gold = 100 }, Info = new CharacterInfo { HP = 100 } };
        player.Info.Inventory[0] = item;
        var request = new C.RecycleItem { RequestId = 1, UniqueID = 7, Count = 3, BelowQuality = EquipmentGrade.Superior };
        player.RecycleItem(request);
        var result = player.Packets.OfType<S.RecycleItemResult>().Last();
        check(result.Success && item.Count == 7 && player.Account.Gold == 250 && result.Gold == 150, "远程回收没有按真实数量/半价结算");
        player.RecycleItem(request);
        check(item.Count == 7 && player.Account.Gold == 250 && player.Packets.OfType<S.DeleteItem>().Count() == 1, "重复回收重复销毁物品或增加金币");
        void Refused(int id, ushort count)
        {
            var before = player.Account.Gold; var number = item.Count;
            player.RecycleItem(new C.RecycleItem { RequestId = id, UniqueID = 7, Count = count });
            check(!player.Packets.OfType<S.RecycleItemResult>().Last().Success && player.Account.Gold == before && item.Count == number, "回收拒绝后资产变化");
        }
        Refused(2, 0); Refused(3, 8);
        item.Info.Bind = BindMode.DontSell; Refused(4, 1); item.Info.Bind = BindMode.None;
        item.Info.Type = ItemType.Quest; Refused(5, 1); item.Info.Type = ItemType.Meat;
        item.AddedStats[Stat.MaxDC] = 1; Refused(6, 1); item.AddedStats.Clear();
        player.Dead = true; Refused(7, 1); player.Dead = false;
        player.Account.Gold = uint.MaxValue; Refused(8, 1); player.Account.Gold = 250;
        player.RecycleItem(new C.RecycleItem { RequestId = 9, UniqueID = 7, Count = 7 });
        check(player.Info.Inventory[0] == null && player.Account.Gold == 600, "整叠回收未清空唯一编号或金额错误");
        QualityThreshold(check, player); Unidentified(check);
        var wasServer = Packet.IsServer;
        try
        {
            Packet.IsServer = true;
            var received = (C.RecycleItem)Packet.ReceivePacket(request.GetPacketBytes().ToArray(), out var extra);
            check(received.UniqueID == 7 && received.Count == 3 && received.RequestId == 1 && received.BelowQuality == EquipmentGrade.Superior && extra.Length == 0, "回收请求协议字段错误");
            Packet.IsServer = false;
            var reply = (S.RecycleItemResult)Packet.ReceivePacket(result.GetPacketBytes().ToArray(), out extra);
            check(reply.Success && reply.Gold == 150 && reply.UniqueID == 7 && extra.Length == 0, "回收结果协议字段错误");
        }
        finally { Packet.IsServer = wasServer; }
    }

    private static void QualityThreshold(Action<bool, string> check, Player player)
    {
        var info = new ItemInfo { Index = 9, Name = "品质上限回收检查", Type = ItemType.Weapon, Price = 1000, Durability = 10000 };
        var item = new UserItem(info) { UniqueID = 9, EquipmentQuality = EquipmentGrade.Fine, Identified = true, CurrentDura = 10000, MaxDura = 10000 };
        player.Info.Inventory[10] = item;
        var gold = player.Account.Gold;
        player.RecycleItem(new C.RecycleItem { RequestId = 10, UniqueID = item.UniqueID, Count = 1, BelowQuality = EquipmentGrade.Fine });
        check(!player.Packets.OfType<S.RecycleItemResult>().Last().Success && player.Info.Inventory[10] == item && player.Account.Gold == gold,
            "旧客户端品质边界没有保持兼容");
        player.RecycleItem(new C.RecycleItem { RequestId = 11, UniqueID = item.UniqueID, Count = 1, BelowQuality = EquipmentGrade.Superior });
        check(player.Packets.OfType<S.RecycleItemResult>().Last().Success && player.Info.Inventory[10] == null,
            "未高于保留品质的装备仍被服务端拒绝回收");
        var protectedItem = new UserItem(info) { UniqueID = 10, EquipmentQuality = EquipmentGrade.Superior, Identified = true, CurrentDura = 10000, MaxDura = 10000 };
        player.Info.Inventory[10] = protectedItem; gold = player.Account.Gold;
        player.RecycleItem(new C.RecycleItem { RequestId = 12, UniqueID = protectedItem.UniqueID, Count = 1, BelowQuality = EquipmentGrade.Superior });
        check(!player.Packets.OfType<S.RecycleItemResult>().Last().Success && player.Info.Inventory[10] == protectedItem && player.Account.Gold == gold,
            "高于保留品质的装备仍被回收或拒绝时资产改变");
        player.RecycleItem(new C.RecycleItem { RequestId = 13, UniqueID = protectedItem.UniqueID, Count = 1, BelowQuality = (EquipmentGrade)255 });
        check(!player.Packets.OfType<S.RecycleItemResult>().Last().Success && player.Info.Inventory[10] == protectedItem && player.Account.Gold == gold,
            "无效品质保护档位仍被服务端接受");
        player.RecycleItem(new C.RecycleItem { RequestId = 14, UniqueID = protectedItem.UniqueID, Count = 1, BelowQuality = EquipmentGrade.Legacy });
        check(player.Packets.OfType<S.RecycleItemResult>().Last().Success && player.Info.Inventory[10] == null,
            "关闭品质保护后仍被服务端品质检查拦截");
        player.Info.Inventory[10] = null;
        var appraisedInfo = new ItemInfo { Index = 11, Name = "品质加成回收检查", Type = ItemType.Weapon, Price = 1000, Durability = 10000,
            Stats = new Stats { [Stat.MinDC] = 2, [Stat.MaxDC] = 6 } };
        var appraised = new UserItem(appraisedInfo) { UniqueID = 11, EquipmentQuality = EquipmentGrade.Excellent,
            QualityAffix = EquipmentQualityAffix.Scaled, Identified = true, CurrentDura = 10000, MaxDura = 10000 };
        appraised.AddedStats.Add(EquipmentAppraisal.Bonuses(appraised)); player.Info.Inventory[10] = appraised; gold = player.Account.Gold;
        player.RecycleItem(new C.RecycleItem { RequestId = 15, UniqueID = appraised.UniqueID, Count = 1, BelowQuality = EquipmentGrade.Legacy });
        check(player.Packets.OfType<S.RecycleItemResult>().Last().Success && player.Info.Inventory[10] == null && player.Account.Gold > gold,
            "服务端仍把已鉴定装备的品质固有加成当成强化而拒绝回收");
        var special = new UserItem(appraisedInfo) { UniqueID = 12, EquipmentQuality = EquipmentGrade.Supreme,
            QualityAffix = EquipmentQualityAffix.Paralysis, Identified = true, CurrentDura = 10000, MaxDura = 10000 };
        special.AddedStats.Add(EquipmentAppraisal.Bonuses(special)); player.Info.Inventory[10] = special;
        player.RecycleItem(new C.RecycleItem { RequestId = 16, UniqueID = special.UniqueID, Count = 1, BelowQuality = EquipmentGrade.Legacy });
        check(!player.Packets.OfType<S.RecycleItemResult>().Last().Success && player.Info.Inventory[10] == special,
            "带有品质特效的极品武器进入自动回收");
    }

    private static void Unidentified(Action<bool, string> check)
    {
        var info = new ItemInfo { Index = 8, Name = "未鉴定回收检查", Type = ItemType.Weapon, Price = 1000, Durability = 10000 };
        var state = new GameState(); state.Apply(new S.UserInformation { ObjectID = 1, HP = 100, Inventory = new UserItem[86], Equipment = new UserItem[14], QuestInventory = [] });
        var prefs = new ClientPreferences { AutoSell = true, SellWhitelist = false };
        foreach (var grade in Enum.GetValues<EquipmentGrade>().Where(g => g != EquipmentGrade.Legacy))
        {
            var item = new UserItem(info) { UniqueID = (ulong)(100 + (int)grade), EquipmentQuality = grade, CurrentDura = 10000, MaxDura = 10000 };
            prefs.RecycleEquipmentProtectAboveQuality = grade;
            state.User!.Inventory[6] = item; prefs.ItemRules.Clear();
            check(!ClientAutoSell.Allowed(state, prefs, item) && ItemRecycling.Rejection(item).Length > 0, "未明确勾选也自动回收未鉴定装备");
            prefs.ItemRules[info.FriendlyName] = ItemActions.Display | ItemActions.Recycle;
            check(ClientAutoSell.Allowed(state, prefs, item) && ItemRecycling.Rejection(item, true, prefs.RecycleEquipmentProtectAboveQuality).Length == 0,
                "品质等于保留档位时未鉴定装备仍不能回收");
            var player = new Player { Account = new AccountInfo(), Info = new CharacterInfo { HP = 100 } }; player.Info.Inventory[6] = item;
            var request = new C.RecycleItem { RequestId = 1, UniqueID = item.UniqueID, Count = 1,
                BelowQuality = grade == EquipmentGrade.Supreme ? EquipmentGrade.Legacy : (EquipmentGrade)((byte)grade + 1) };
            player.RecycleItem(request); player.RecycleItem(request);
            check(player.Info.Inventory[6] == null && player.Account.Gold == 500 && player.Packets.OfType<S.DeleteItem>().Count() == 1,
                "明确勾选的未鉴定装备未按保留档位、计价或幂等处理");
            item.Identified = true;
            if (grade > EquipmentGrade.Normal)
            {
                prefs.RecycleEquipmentProtectAboveQuality = (EquipmentGrade)((byte)grade - 1);
                check(!ClientAutoSell.Allowed(state, prefs, item) && ItemRecycling.Rejection(item, true, prefs.RecycleEquipmentProtectAboveQuality).Length > 0,
                    "高于保留档位的已鉴定装备被回收");
            }
            prefs.RecycleEquipmentQualityProtection = false;
            check(ClientAutoSell.Allowed(state, prefs, item) && ItemRecycling.Rejection(item, true, null).Length == 0,
                "关闭品质保护后仍被品质档位拦截");
            prefs.RecycleEquipmentQualityProtection = true;
            item.Identified = false; item.AddedStats[Stat.MaxDC] = 1;
            check(ItemRecycling.Rejection(item, true).Length > 0, "允许未鉴定回收时放行强化资产");
        }
    }

    public static async Task VerifySaved(int port, string record)
    {
        if (!new Mir2.Hosting.ProjectPaths().Data.Contains("mir2-actions.", StringComparison.Ordinal))
            throw new InvalidOperationException("回收恢复检查仅允许隔离版本。");
        Packet.IsServer = false;
        using var connection = new GameConnection();
        var state = new GameState(); var packets = new List<Packet>();
        async Task Until(Func<bool> condition)
        {
            var timer = Stopwatch.StartNew();
            while (!condition())
            {
                while (connection.Received.TryDequeue(out var packet)) { state.Apply(packet); packets.Add(packet); }
                if (connection.Errors.TryDequeue(out var error)) throw new IOException(error);
                if (timer.ElapsedMilliseconds > 15000) throw new TimeoutException("回收恢复检查未收到原TCP回执。");
                await Task.Delay(20);
            }
        }
        await connection.Connect("127.0.0.1", port); await Until(() => packets.OfType<S.Connected>().Any());
        await connection.Send(new C.ClientVersion { VersionHash = [] }); await Until(() => packets.OfType<S.ClientVersion>().Any());
        await connection.Send(new C.Login { AccountID = "NativeWizard", Password = "Native123" }); await Until(() => state.Characters.Count > 0);
        await connection.Send(new C.StartGame { CharacterIndex = state.Characters.Single().Index }); await Until(() => state.User != null);
        var snapshot = JsonSerializer.Serialize(new { state.User!.Gold, Items = state.User.Inventory.Where(item => item != null).OrderBy(item => item.UniqueID).Select(item => new { item.UniqueID, item.ItemIndex, item.Count }) });
        if (snapshot != File.ReadAllText(record)) throw new Exception("回收后的金币、物品唯一编号及数量未完整保存恢复。");
        await connection.Send(new C.LogOut()); await Until(() => packets.OfType<S.LogOutSuccess>().Any());
        Console.WriteLine("PASS recycling original TCP restart: gold, inventory IDs/counts and protected items preserved.");
    }
}
