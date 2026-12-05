using Crystal.Native;
using Mir2.Companions;
using S = ServerPackets;

internal static class EquipmentScoringChecks
{
    public static void Run(Action<bool, string> check)
    {
        ulong id = 98000;
        UserItem Gear(params (Stat Stat, int Value)[] values)
        {
            var stats = new Stats(); foreach (var pair in values) stats[pair.Stat] = pair.Value;
            return new(new ItemInfo { Index = (int)id, Name = "评分回归", Type = ItemType.Bracelet, Price = 1000, Durability = 7000, Stats = stats })
                { UniqueID = id++, Identified = true, EquipmentQuality = EquipmentGrade.Normal, CurrentDura = 7000, MaxDura = 7000 };
        }
        check(!EquipmentScoring.Matches(new ItemInfo(), (MirClass)255), "未知职业被位移截断当成通用职业");
        var physical = Gear((Stat.MinDC, 2), (Stat.MaxDC, 6));
        var magical = Gear((Stat.MinMC, 2), (Stat.MaxMC, 6));
        var spiritual = Gear((Stat.MinSC, 2), (Stat.MaxSC, 6));
        foreach (var role in Enum.GetValues<MirClass>())
        {
            var main = role == MirClass.Taoist ? spiritual : role is MirClass.Wizard or MirClass.Archer ? magical : physical;
            check(EquipmentScoring.Value(main, role) > EquipmentScoring.Value(role is MirClass.Wizard or MirClass.Taoist ? physical : spiritual, role), "五职业没有优先自己的主属性");
            check(CompanionInventoryRules.EquipmentValue(main, role, true) == EquipmentScoring.Value(main, role) &&
                CompanionInventoryRules.EquipmentValue(main, role, false) == EquipmentScoring.Value(main, role), "微端/陪玩或学技能前后评分不一致");
        }
        check(EquipmentScoring.Value(physical, MirClass.Archer) > 0 && EquipmentScoring.Value(magical, MirClass.Archer) > EquipmentScoring.Value(physical, MirClass.Archer), "弓手漏算普射DC或技能箭MC");
        var mixed = Gear((Stat.MinDC, 1), (Stat.MaxDC, 8));
        check(EquipmentScoring.Better(mixed, physical, MirClass.Warrior), "拒绝主属性综合提升的合理上下限取舍");
        check(!EquipmentScoring.Better(physical, mixed, MirClass.Warrior) && !EquipmentScoring.Better(physical, physical.Clone(), MirClass.Warrior), "降级或同分仍换装");
        var mana = Gear((Stat.MP, 1000)); check(!EquipmentScoring.Better(mana, physical, MirClass.Warrior), "战士因为非主属性魔力换下攻击装备");
        mixed.Info.Price = uint.MaxValue; mixed.Info.RequiredAmount = 255;
        check(EquipmentScoring.Value(mixed, MirClass.Warrior) == 45, "评分错误使用售价或等级");
        physical.AddedStats[Stat.MaxDC] = 2; check(EquipmentScoring.Value(physical, MirClass.Warrior) == 50, "遗漏真实附加属性"); physical.AddedStats.Clear();
        physical.Slots = [Gear((Stat.MaxDC, 2))]; check(EquipmentScoring.Value(physical, MirClass.Warrior) == 50, "遗漏有效镶嵌属性"); physical.Slots = [];
        physical.EquipmentQuality = EquipmentGrade.Supreme; physical.Identified = false; physical.AddedStats[Stat.MaxDC] = 100;
        check(EquipmentScoring.Value(physical, MirClass.Warrior) == 40, "未鉴定评分泄露隐藏品质或加成"); physical.Identified = true; physical.AddedStats.Clear();
        physical.Info.Unique = SpecialItemMode.Teleport; check(!EquipmentScoring.Better(mixed, physical, MirClass.Warrior), "数值换装破坏特殊效果"); physical.Info.Unique = SpecialItemMode.None;
        physical.Info.Stats[Stat.Unknown] = 1; check(!EquipmentScoring.Better(mixed, physical, MirClass.Warrior), "未知附属效果被当作零价值"); physical.Info.Stats[Stat.Unknown] = 0;
        physical.Info.Stats[(Stat)254] = 1; check(!EquipmentScoring.Better(mixed, physical, MirClass.Warrior), "未定义枚举属性被当成零价值"); physical.Info.Stats[(Stat)254] = 0;
        var gear = new UserItem?[14]; gear[5] = physical; gear[6] = physical.Clone();
        var sets = new EquipmentSetCatalog { Sets = [new() { Id = 1, Items = [physical.ItemIndex] }] };
        check(CompanionInventoryRules.UpgradeSlot(mixed, gear, MirClass.Warrior, false, sets) == -1, "陪玩评分换装拆掉配置套装");
        var state = new GameState(); state.Apply(new S.UserInformation { ObjectID = 88, RealId = 88, Class = MirClass.Warrior, HP = 100, Level = 40,
            Inventory = new UserItem[80], Equipment = new UserItem[14], QuestInventory = [] });
        var glove = Gear((Stat.MaxAC, 2)); glove.Info.Name = "皮制手套"; glove.EquipmentQuality = EquipmentGrade.Fine;
        var bracelet = Gear((Stat.MaxAC, 2), (Stat.MinDC, 2), (Stat.MaxDC, 2)); bracelet.Info.Name = "力士手镯"; bracelet.CurrentDura = 0;
        state.User!.Inventory[6] = glove; state.User.Equipment[5] = bracelet; state.User.Equipment[6] = bracelet.Clone(); state.User.Equipment[6].UniqueID++;
        var prefs = new ClientPreferences { AutoSell = true, RecycleWeakerEquipment = true, RecycleOtherClassEquipment = true,
            RecycleEquipmentQualityProtection = true, RecycleEquipmentProtectAboveQuality = EquipmentGrade.Superior };
        check(ClientAutoSell.Allowed(state, prefs, glove) && ClientAutoEquip.Next(state, new HashSet<ulong>()) == null, "截图复现：破损双力士手镯阻止皮制手套回收或引发降级穿戴");
        state.User.Equipment[6] = null; check(!ClientAutoSell.Allowed(state, prefs, glove), "评分回收漏掉双槽空位保护");
        state.User.Equipment[6] = Gear((Stat.MaxAC, 1)); check(!ClientAutoSell.Allowed(state, prefs, glove), "评分回收销毁弱槽可用的提升");
    }
}
