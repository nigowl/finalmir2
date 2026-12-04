using Crystal.Native;
using Mir2.Companions;
using Mir2.Companion;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

internal static class ItemFailureChecks
{
    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet packet) => Packets.Add(packet);
        public override void ReceiveChat(string text, ChatType type) => Packets.Add(new S.Chat { Message = text, Type = type });
        public bool Usable(UserItem item, Action<string>? rejection = null) => CanUseItem(item, rejection);
    }
    public static void Run(Action<bool, string> check)
    {
        var player = new Player { Info = new CharacterInfo { Index = 17, Level = 31, Class = MirClass.Warrior, Gender = MirGender.Male },
            Account = new AccountInfo { Gold = 50000 }, CurrentMap = new Map(new MapInfo()),
            Stats = new Stats { [Stat.WearWeight] = 10, [Stat.HandWeight] = 10 }, ItemFailureReasons = true };
        var ring = new UserItem(new ItemInfo { Type = ItemType.Ring, RequiredType = RequiredType.Level, RequiredAmount = 35, Weight = 1 }) { UniqueID = 101 };
        player.Info.Inventory[0] = ring;
        string reason = "";
        check(!player.CanEquipItem(ring, 7, rejection: text => reason = text) && reason.Contains("35级") && reason.Contains("31级"), "等级失败没有真实所需/当前数值");
        var quiet = player.Packets.Count;
        check(!player.CanEquipItem(ring, 7) && player.Packets.Count == quiet, "陪玩预检新增聊天或写入副作用");
        player.EquipItem(MirGridType.Inventory, ring.UniqueID, 7);
        check(player.Packets[^2] is S.ItemActionFailure { UniqueID: 101, Grid: MirGridType.Inventory } failure && failure.Reason == reason &&
            player.Packets[^1] is S.EquipItem { Success: false } && player.Info.Inventory[0] == ring && player.Info.Equipment[7] == null && player.Account.Gold == 50000,
            "穿戴拒绝缺关联原因/原回执，或改动资产");
        ring.Info.RequiredAmount = 0; ring.Info.RequiredClass = RequiredClass.Wizard;
        check(!player.CanEquipItem(ring, 7, rejection: text => reason = text) && reason.Contains("法师"), "职业提示没有可用职业");
        ring.Info.RequiredClass = RequiredClass.None; ring.Info.RequiredGender = RequiredGender.Female;
        check(!player.CanEquipItem(ring, 7, rejection: text => reason = text) && reason.Contains("女性"), "性别提示错误");
        ring.Info.RequiredGender = RequiredGender.None; ring.Info.Weight = 20;
        check(!player.CanEquipItem(ring, 7, rejection: text => reason = text) && reason.Contains("20") && reason.Contains("10"), "穿戴重量没有所需/上限");
        ring.Info.Weight = 1; player.RidingMount = true;
        check(!player.CanEquipItem(ring, 7, rejection: text => reason = text) && reason.Contains("下马"), "骑乘换装缺明确原因");
        for (var family = 0; family < PetCompanions.PetNames.Length; family++)
        {
            var contract = new UserItem(new ItemInfo { Type = ItemType.Pets, Shape = (short)PetCompanions.Type(family, 1) });
            check(player.Usable(contract, text => reason = text), "骑乘仍拒绝新装饰宠物灵契");
        }
        var book = new UserItem(new ItemInfo { Type = ItemType.Book, Shape = (short)Spell.Fencing });
        check(!player.Usable(book, text => reason = text) && reason.Contains("下马"), "骑乘错误放开普通书籍");
        player.RidingMount = false; player.Info.Magics.Add(new UserMagic(Spell.Fencing));
        check(!player.Usable(book, text => reason = text) && reason.Contains("已经学会"), "重复技能书缺明确原因");
        var potion = new UserItem(new ItemInfo { Type = ItemType.Potion }) { UniqueID = 102, Count = 5 };
        player.Info.Inventory[1] = potion; player.CurrentMap.Info.NoDrug = true; player.Packets.Clear();
        player.UseItem(potion.UniqueID);
        check(player.Packets.OfType<S.ItemActionFailure>().Single().Reason.Length > 0 && player.Packets.Last() is S.UseItem { Success: false } && potion.Count == 5,
            "禁药拒绝没有原因或扣除了药品");
        player.CurrentMap.Info.NoDrug = false; potion.SoulBoundId = 999; player.Packets.Clear(); player.UseItem(potion.UniqueID);
        check(player.Packets.OfType<S.ItemActionFailure>().Single().Reason.Contains("绑定其他") && potion.Count == 5, "绑定他人物品仍被消耗");
        var state = new GameState(); var messages = new List<string>(); state.Message += messages.Add;
        var info = new S.UserInformation { ObjectID = 123, Inventory = new UserItem[80], Equipment = new UserItem[14], QuestInventory = new UserItem[40] };
        info.Inventory[0] = potion; state.Apply(info); messages.Clear();
        state.Apply(new S.ItemActionFailure { Grid = MirGridType.Inventory, UniqueID = 102, Reason = "需要35级，当前31级。" });
        check(messages.Count == 0 && potion.Count == 5, "原因包独自解锁或改动资产");
        state.Apply(new S.UseItem { Grid = MirGridType.Inventory, UniqueID = 101, Success = false });
        check(!messages.Last().Contains("35级"), "不同唯一编号串用失败原因");
        state.Apply(new S.UseItem { Grid = MirGridType.Inventory, UniqueID = 102, Success = false });
        check(messages.Last() == "需要35级，当前31级。" && potion.Count == 5, "原失败回执未显示对应具体原因");
        state.Apply(new S.UseItem { Grid = MirGridType.Inventory, UniqueID = 102, Success = false });
        check(!messages.Last().Contains("35级"), "旧失败原因没有消费");
        var bytes = new S.ItemActionFailure { Grid = MirGridType.HeroInventory, UniqueID = 999, Reason = "英雄：穿戴负重不足。" }.GetPacketBytes().ToArray();
        Packet.IsServer = false; var parsed = Packet.ReceivePacket(bytes, out var extra) as S.ItemActionFailure;
        check(parsed?.UniqueID == 999 && parsed.Grid == MirGridType.HeroInventory && parsed.Reason.Contains("负重") && (extra == null || extra.Length == 0), "追加失败包往返损坏");
        Packet.IsServer = true; var request = Packet.ReceivePacket(new C.ItemFailureRequest().GetPacketBytes().ToArray(), out _);
        check(request is C.ItemFailureRequest, "失败能力订阅无法读取");
        var equipment = new UserItem?[14]; var mount = new UserItem(new ItemInfo { Type = ItemType.Mount, Durability = 1000 }) { CurrentDura = 1000 };
        check(CompanionInventoryRules.UpgradeSlot(mount, equipment, MirClass.Warrior, false) == 13, "陪玩不会穿戴首只坐骑");
        equipment[13] = mount;
        check(CompanionInventoryRules.UpgradeSlot(mount, equipment, MirClass.Warrior, false) == -1, "陪玩替换已有坐骑");
        var petInfo = new UserIntelligentCreature(PetCompanions.Type(0, 1), 0);
        var petActor = new IntelligentCreatureObject(new MonsterInfo { AI = 64, Effect = 40 }) { Master = player, CreatureInfo = petInfo };
        check(petActor.Name == player.Name + "的宠物", "场景宠物名称仍包含品种/等级/多行文本");
        for (var level = 1; level <= 9; level++)
        {
            var type = PetCompanions.Type(0, level); petActor.PetType = type; petActor.RefreshAll();
            check(petActor.MoveSpeed == PetCompanions.MoveMilliseconds(type) &&
                IntelligentCreatureInfo.GetCreatureInfo(type).AutoPickupRange == PetCompanions.PickupRange(type), "宠物真实速度或拾取范围不随等级同步");
            if (level > 1) check(PetCompanions.PickupRange(type) > PetCompanions.PickupRange(PetCompanions.Type(0, level - 1)) &&
                PetCompanions.MoveMilliseconds(type) < PetCompanions.MoveMilliseconds(PetCompanions.Type(0, level - 1)) &&
                PetCompanions.PickupMilliseconds(type) < PetCompanions.PickupMilliseconds(PetCompanions.Type(0, level - 1)), "宠物升级三项成长没有严格增加");
        }
        check(CompanionPetPresentation.Scale(new Actor { AI = 64, MasterObjectId = 123 }) == .75f &&
            CompanionPetPresentation.Scale(new Actor { AI = 0, MasterObjectId = 123 }) == 1, "宠物缩放影响了普通道士召唤物");
        var npc = new NPCObject(new NPCInfo());
        npc.VisibleLog[player.Info.Index] = false;
        check(npc.IsVisibleTo(player), "离开视野的NPC发送缓存被误当任务访问权限");
        npc.Info.MinLev = 60; check(!npc.IsVisibleTo(player), "远程NPC资格绕过等级限制"); npc.Info.MinLev = 0;
        npc.Info.ClassRequired = "Wizard"; check(!npc.IsVisibleTo(player), "远程NPC资格绕过职业限制");
        var path = new CompanionPath(); var occupied = new HashSet<System.Drawing.Point>();
        check(path.Next(new(1, 1), new(10, 1), 0, point => point.Y == 1, occupied, run: true, runDistance: 3) == new System.Drawing.Point(4, 1), "坐骑路线没有三格合并");
        check(path.Next(new(4, 1), new(10, 1), 0, point => point.Y == 1, occupied, run: true, runDistance: 3) == new System.Drawing.Point(7, 1), "三格回执后缓存路线不衔接");
        occupied.Add(new(9, 1));
        var next = path.Next(new(7, 1), new(10, 1), 0, point => point.Y == 1, occupied, run: true, runDistance: 3);
        check(next != new System.Drawing.Point(10, 1), "三格跑步跨过动态占格");
    }
}
