using System.Reflection;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

internal static class PetExpansionChecks
{
    private sealed class Owner : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet packet) => Packets.Add(packet);
        public bool CastingAllowed => CanCast;
    }
    public static void Run(Action<bool, string> check)
    {
        check(PetCompanions.PetNames.Length == 20 && PetCompanions.PetNames.Distinct().Count() == 20 && PetCompanions.MountNames.Length == 47 && PetCompanions.MountNames.Distinct().Count() == 47, "品种不完整或重名");
        check(Enumerable.Range(0, 256).Count(type => PetCompanions.IsPet((IntelligentCreatureType)type)) == 180 && !PetCompanions.IsPet(IntelligentCreatureType.None), "模板与原99空值冲突");
        for (var family = 0; family < PetCompanions.MountNames.Length; family++)
        for (var level = 1; level <= 9; level++)
        {
            var item = new ItemInfo { Name = PetCompanions.MountItemName(level, family), Type = ItemType.Mount, Shape = (short)family };
            check(PetCompanions.MountLevel(item) == level && PetCompanions.NextMountName(item) == PetCompanions.MountItemName(level + 1, family), "进阶改变坐骑品种");
        }
        for (var level = 1; level <= 9; level++)
            check(PetCompanions.UpgradeFragments(level) == level * 10 && PetCompanions.RecoveryPerSecond(level) == level * 5, "升级材料或恢复成长错误");
        for (var level = 1; level < 96; level++) check(PetCompanions.FragmentDropPercent(level + 1) > PetCompanions.FragmentDropPercent(level), "怪物等级升高未提高掉率");
        check(PetCompanions.FragmentDropPercent(1000) == 5m && PetCompanions.FragmentDropPercent(0) == .2m, "掉率上下界错误");
        check(PetCompanions.FragmentDropPercent(1) == .25m && PetCompanions.FragmentDropPercent(40) == 2.2m, "低级与中级碎片掉率未精确降低十倍");
        foreach (var name in new[] { PetCompanions.PetFragment, PetCompanions.MountFragment })
        {
            var drop = new DropInfo { Item = new ItemInfo { Name = name, Type = ItemType.CraftingMaterial }, Probability = 1m };
            check(Server.MirObjects.Monsters.HarvestMonster.GroundSupply(drop), "动物碎片没有直接落地");
            drop.QuestRequired = true; check(!Server.MirObjects.Monsters.HarvestMonster.GroundSupply(drop), "任务掉落被无条件公开");
        }
        check(!Server.MirObjects.Monsters.HarvestMonster.GroundSupply(new DropInfo { Item = new ItemInfo { Name = "普通矿石", Type = ItemType.CraftingMaterial } }), "改变了普通割取材料规则");
        var map = new Map(new MapInfo { Index = -901 }) { Width = 8, Height = 8, Cells = new Cell[8, 8] };
        for (var y = 0; y < 8; y++) for (var x = 0; x < 8; x++) map.Cells[x, y] = new Cell();
        var owner = new Owner { Info = new CharacterInfo { Index = 70001, HP = 100, MP = 100 }, Account = new AccountInfo { Gold = 50000 },
            CurrentMap = map, CurrentLocation = new(3, 3), Stats = new Stats { [Stat.HP] = 1000, [Stat.MP] = 1000 }, CreatureSummoned = true, SummonedCreatureType = PetCompanions.Type(0, 1) };
        var material = new ItemInfo { Index = -901, Name = PetCompanions.PetFragment, Type = ItemType.CraftingMaterial, StackSize = 999 };
        owner.Info.Mount = new MountInfo(owner); owner.RidingMount = true;
        foreach (var family in Enumerable.Range(0, PetCompanions.MountNames.Length))
        {
            owner.Info.Equipment[(int)EquipmentSlot.Mount] = new UserItem(new ItemInfo { Name = PetCompanions.MountItemName(1, family), Shape = (short)family, Type = ItemType.Mount });
            check(owner.Mount.CanAttack && owner.CanAttack && owner.CastingAllowed, "新坐骑仍被旧战铃条件拦住");
        }
        owner.Info.Equipment[(int)EquipmentSlot.Mount] = new UserItem(new ItemInfo { Name = "原有坐骑", Type = ItemType.Mount, Slots = 5 });
        check(!owner.Mount.CanAttack, "放宽了普通旧坐骑战铃要求");
        owner.Info.Equipment[(int)EquipmentSlot.Mount].Slots[(int)MountSlot.Bells] = new UserItem(new ItemInfo()); check(owner.Mount.CanAttack, "旧坐骑装备战铃后仍不能攻击");
        owner.Info.Equipment[(int)EquipmentSlot.Mount] = null; owner.RidingMount = false;
        foreach (var role in Enum.GetValues<MirClass>())
        foreach (var action in new[] { MirAction.Attack1, MirAction.AttackRange1, MirAction.AttackRange2, MirAction.AttackRange3, MirAction.Spell })
            check(Client.MirObjects.OriginalPlayerArt.Animation(role, -1, action, true) == MirAction.MountAttack, "骑乘攻击/施法仍使用负坐骑帧偏移");
        Envir.Main.ItemInfoList.Add(material);
        try
        {
            var spend = typeof(PlayerObject).GetMethod("SpendCompanionUpgrade", BindingFlags.Instance | BindingFlags.NonPublic)!;
            bool Spend() => (bool)spend.Invoke(owner, [PetCompanions.PetFragment, 1])!;
            owner.Info.QuestInventory[0] = new UserItem(material) { UniqueID = 901, Count = 6 };
            owner.Info.Inventory[6] = new UserItem(material) { UniqueID = 902, Count = 3 };
            owner.Info.Inventory[7] = new UserItem(material) { UniqueID = 903, Count = 999, SoulBoundId = 123 };
            check(!Spend() && owner.Account.Gold == 50000 && owner.Info.QuestInventory[0].Count == 6 && owner.Info.Inventory[6].Count == 3, "材料不足仍扣钱/材料，或消耗他人绑定材料");
            owner.Info.Inventory[6].Count = 4; owner.Account.Gold = 9999;
            check(!Spend() && owner.Info.Inventory[6].Count == 4 && owner.Account.Gold == 9999, "金币不足仍消耗材料");
            owner.Account.Gold = 50000; owner.Packets.Clear();
            check(Spend() && owner.Account.Gold == 40000 && owner.Info.QuestInventory[0] == null && owner.Info.Inventory[6] == null && owner.Info.Inventory[7].Count == 999, "跨普通/材料包扣除未守恒");
            check(owner.Packets.OfType<ServerPackets.DeleteQuestItem>().Single().Count == 6 && owner.Packets.OfType<ServerPackets.DeleteItem>().Single().Count == 4 && owner.Packets.OfType<ServerPackets.LoseGold>().Single().Gold == 10000, "升级消耗原回执不完整");
            check(!Spend() && owner.Account.Gold == 40000, "重复消耗通过或不足后扣款");
            var tick = typeof(PlayerObject).GetMethod("ProcessCompanionRecovery", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var next = typeof(PlayerObject).GetField("nextCompanionRecovery", BindingFlags.Instance | BindingFlags.NonPublic)!;
            void Tick() { next.SetValue(owner, 0L); tick.Invoke(owner, null); }
            Tick(); check(owner.HP == 105 && owner.MP == 105, "一级宠物未每秒回5血5蓝");
            tick.Invoke(owner, null); check(owner.HP == 105 && owner.MP == 105, "同秒重复恢复");
            owner.Info.Equipment[(int)EquipmentSlot.Mount] = new UserItem(new ItemInfo { Name = PetCompanions.MountItemName(1, 18), Type = ItemType.Mount, Shape = 18 }) { CurrentDura = 1000 };
            Tick(); check(owner.HP == 115 && owner.MP == 115, "一级坐骑恢复未叠加");
            owner.SummonedCreatureType = PetCompanions.Type(19, 9); owner.Info.Equipment[(int)EquipmentSlot.Mount].Info.Name = PetCompanions.MountItemName(9, 18);
            Tick(); check(owner.HP == 205 && owner.MP == 205, "九级宠物/坐骑恢复成长错误");
            map.Info.NoDrug = true; Tick(); check(owner.HP == 205 && owner.MP == 205, "禁药地图仍恢复"); map.Info.NoDrug = false;
            owner.Dead = true; Tick(); check(owner.HP == 205, "死亡仍恢复"); owner.Dead = false;
            owner.TradePartner = new Owner(); Tick(); check(owner.HP == 205, "交易时仍恢复"); owner.TradePartner = null;
            owner.CreatureSummoned = false; owner.Info.Equipment[(int)EquipmentSlot.Mount] = null; Tick(); check(owner.HP == 205, "卸下仍恢复");
            owner.CreatureSummoned = true; owner.HP = owner.MP = 999; Tick(); check(owner.HP == 1000 && owner.MP == 1000, "恢复突破上限");
        }
        finally { Envir.Main.ItemInfoList.Remove(material); }
    }
}
