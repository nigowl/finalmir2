using Crystal.Native;
using S = ServerPackets;

internal static class ClientAutoEquipChecks
{
    public static void Run(Action<bool, string> check)
    {
        EquipmentScoringChecks.Run(check);
        check(!new ClientPreferences().AutoEquip, "自动穿戴默认开启");
        var file = Path.Combine(Path.GetTempPath(), "settings.json");
        string Profile(string server, string version, uint role) => ClientPreferences.CharacterFile(file, server, version, role);
        var first = Profile("http://localhost:5080", "default", 1);
        check(first == Profile("http://localhost:5080/", "default", 1), "相同角色的设置路径不稳定");
        check(new[] { first, Profile("http://localhost:5080", "default", 2), Profile("http://localhost:5081", "default", 1),
            Profile("http://localhost:5080", "other", 1) }.Distinct().Count() == 4, "角色/服务器/版本设置混用");
        check(!first.Contains("http:") && Path.GetFullPath(first).StartsWith(Path.GetTempPath().TrimEnd('/')), "设置路径包含未处理的服务器输入");
        var state = new GameState();
        state.Apply(new S.UserInformation { ObjectID = 1, RealId = 1, HP = 100, Level = 40, Class = MirClass.Warrior, Gender = MirGender.Male,
            Inventory = new UserItem[20], Equipment = new UserItem[14], QuestInventory = [] });
        ulong id = 10;
        UserItem Gear(ItemType type, int min, int max) => new(new ItemInfo { Index = (int)id, Name = "自动穿戴测试", Type = type,
            RequiredClass = RequiredClass.Warrior, RequiredAmount = 1, Durability = 10000, Stats = new Stats { [Stat.MinDC] = min, [Stat.MaxDC] = max } })
            { UniqueID = id++, Count = 1, CurrentDura = 10000, MaxDura = 10000, Identified = true, EquipmentQuality = EquipmentGrade.Normal };
        var worn = Gear(ItemType.Weapon, 2, 5); state.User!.Equipment[0] = worn;
        var next = Gear(ItemType.Weapon, 3, 6); state.User.Inventory[6] = next;
        var ignored = new HashSet<ulong>();
        check(ClientAutoEquip.Next(state, ignored)?.Item == next && ClientAutoEquip.Next(state, ignored)?.Slot == 0, "未选择符合职业的严格属性提升");
        var strongest = Gear(ItemType.Weapon, 4, 8); state.User.Inventory[7] = strongest;
        check(ClientAutoEquip.Next(state, ignored)?.Item == strongest, "同部位只提示较弱的升级候选");
        ignored.Add(strongest.UniqueID); ignored.Add(next.UniqueID);
        check(ClientAutoEquip.Next(state, ignored) == null, "取消后重复提示同一件装备");
        state.User.Inventory[7] = null; ignored.Clear();
        next.Info.RequiredClass = RequiredClass.Archer; check(ClientAutoEquip.Next(state, ignored) == null, "战士提示穿弓箭手装备"); next.Info.RequiredClass = RequiredClass.Warrior;
        next.Info.RequiredGender = RequiredGender.Female; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "忽略性别限制"); next.Info.RequiredGender = RequiredGender.None;
        next.Info.RequiredAmount = 41; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "忽略等级限制"); next.Info.RequiredAmount = 1;
        next.Info.RequiredType = RequiredType.MaxDC; next.Info.RequiredAmount = 200; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "忽略属性要求"); next.Info.RequiredType = RequiredType.Level; next.Info.RequiredAmount = 1;
        next.Info.Weight = 100; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "忽略穿戴负重"); next.Info.Weight = 0;
        next.SoulBoundId = 2; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "穿戴他人绑定装备"); next.SoulBoundId = -1;
        next.CurrentDura = 0; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "自动穿戴损坏装备"); next.CurrentDura = 10000;
        next.Info.Stats[Stat.MinDC] = 1; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "提升一项却降低另一项仍自动替换"); next.Info.Stats[Stat.MinDC] = 3;
        worn.AddedStats[Stat.MaxDC] = 2; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "比较遗漏原装备强化"); worn.AddedStats.Clear();
        next.Info.Stats[Stat.MinDC] = 2; next.Info.Stats[Stat.MaxDC] = 5; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "相同属性反复替换"); next.Info.Stats[Stat.MinDC] = 3; next.Info.Stats[Stat.MaxDC] = 6;
        worn.Info.Set = (ItemSet)1; check(!ClientAutoEquip.IsUpgrade(state, next, 0), "普通属性比较破坏原套装"); worn.Info.Set = ItemSet.None;
        state.Me!.Dead = true; check(ClientAutoEquip.Next(state, ignored) == null, "死亡自动提示穿戴"); state.Me.Dead = false;
        state.TradePartner = "测试"; check(ClientAutoEquip.Next(state, ignored) == null, "交易自动提示穿戴"); state.TradePartner = "";
        state.User.Inventory[6] = null;
        var ring = Gear(ItemType.Ring, 3, 6); state.User.Inventory[6] = ring; state.User.Equipment[7] = Gear(ItemType.Ring, 8, 10);
        check(ClientAutoEquip.Next(state, ignored)?.Slot == 8, "双槽未优先填空槽");
        state.User.Equipment[8] = Gear(ItemType.Ring, 1, 2);
        check(ClientAutoEquip.Next(state, ignored)?.Slot == 8, "双槽选中不可提升的一侧");
        state.User.Equipment[7] = Gear(ItemType.Ring, 2, 3);
        check(ClientAutoEquip.Next(state, ignored)?.Slot == 8, "双槽都可升级时没有替换评分最低的一侧");
        var damaged = state.User.Equipment[7]; damaged.CurrentDura = 0;
        check(!ClientAutoEquip.IsUpgrade(state, state.User.Equipment[8], 7), "损坏后把低评分装备当成提升");
        state.Apply(new S.ManageHeroes { CurrentHero = new ClientHeroInformation { Index = 2, Class = MirClass.Wizard } });
        var heroGear = new UserItem[14]; heroGear[0] = Gear(ItemType.Weapon, 1, 2);
        state.Apply(new S.HeroInformation { ObjectID = 20, HP = 100, Level = 30, Class = MirClass.Wizard, Gender = MirGender.Female,
            Equipment = heroGear, Inventory = [], QuestInventory = [] });
        state.Apply(new S.UpdateHeroSpawnState { State = HeroSpawnState.Summoned });
        var heroUpgrade = Gear(ItemType.Weapon, 3, 6); heroUpgrade.Info.RequiredClass = RequiredClass.Wizard;
        state.User.Inventory[7] = heroUpgrade;
        check(ClientAutoEquip.Next(state, ignored, hero: true)?.Item == heroUpgrade, "英雄未使用自己的职业及装备选取升级候选");
        check(!ClientAutoEquip.IsUpgrade(state, heroUpgrade, 0) && ClientAutoEquip.IsUpgrade(state, heroUpgrade, 0, hero: true), "人物与英雄的穿戴资格混用");
        heroUpgrade.Info.RequiredGender = RequiredGender.Male; check(!ClientAutoEquip.IsUpgrade(state, heroUpgrade, 0, hero: true), "英雄忽略自身性别"); heroUpgrade.Info.RequiredGender = RequiredGender.None;
        heroUpgrade.Info.Bind = BindMode.NoHero; check(!ClientAutoEquip.IsUpgrade(state, heroUpgrade, 0, hero: true), "英雄忽略禁止英雄使用标志"); heroUpgrade.Info.Bind = BindMode.None;
        heroUpgrade.Info.RequiredAmount = 31; check(!ClientAutoEquip.IsUpgrade(state, heroUpgrade, 0, hero: true), "英雄使用主人等级穿戴装备"); heroUpgrade.Info.RequiredAmount = 1;
        heroUpgrade.Info.Weight = 255; check(!ClientAutoEquip.IsUpgrade(state, heroUpgrade, 0, hero: true), "英雄忽略自身负重"); heroUpgrade.Info.Weight = 0;
        var heroIgnored = new HashSet<ulong> { heroUpgrade.UniqueID };
        check(ClientAutoEquip.Next(state, heroIgnored, hero: true) == null && ClientAutoEquip.Next(state, ignored, hero: true) != null, "英雄取消记录没有独立生效");
        state.Apply(new S.UpdateHeroSpawnState { State = HeroSpawnState.Dead }); check(ClientAutoEquip.Next(state, ignored, hero: true) == null, "阵亡英雄仍自动穿戴");
        state.Apply(new S.UpdateHeroSpawnState { State = HeroSpawnState.Unsummoned }); check(ClientAutoEquip.Next(state, ignored, hero: true) == null, "休息英雄仍自动穿戴");
        check(state.User.Equipment[0] == worn && state.User.Inventory[6] == ring, "只读候选比较修改了角色资产");
    }
}
