using Crystal.Native;
using System.Text.Json;
using S = ServerPackets;

internal static class EquipmentRecycleChecks
{
    public static void Run(Action<bool, string> check)
    {
        var state = new GameState();
        state.Apply(new S.UserInformation { ObjectID = 1, HP = 100, Class = MirClass.Warrior, Inventory = new UserItem[86], Equipment = new UserItem[14], QuestInventory = [] });
        ulong next = 100;
        UserItem Gear(ItemType type, RequiredClass role, int min = 2, int max = 6) => new(new ItemInfo { Index = (int)next, Name = "装备回收测试", Type = type,
            RequiredClass = role, Price = 1000, Durability = 10000, Stats = new Stats { [Stat.MinDC] = min, [Stat.MaxDC] = max } })
            { UniqueID = next++, EquipmentQuality = EquipmentGrade.Normal, Identified = true, CurrentDura = 10000, MaxDura = 10000 };
        var item = Gear(ItemType.Weapon, RequiredClass.Warrior); state.User!.Inventory[6] = item;
        var worn = Gear(ItemType.Weapon, RequiredClass.Warrior, 5, 10); state.User.Equipment[0] = worn;
        var prefs = new ClientPreferences { RecycleWeakerEquipment = true, RecycleOtherClassEquipment = true };
        bool Allowed() => ClientAutoSell.Allowed(state, prefs, item);
        check(ClientAutoSell.Next(state, prefs, new HashSet<ulong>()) == null && !Allowed(), "未开启自动回收也使用装备条件");
        prefs.AutoSell = true;
        check(Allowed() && ClientAutoSell.Next(state, prefs, new HashSet<ulong>()) == item, "没有选择全部属性较低的同部位装备");
        check(ClientAutoSell.Next(state, prefs, new HashSet<ulong> { item.UniqueID }) == null, "装备条件绕过已提交编号保护");
        var bowState = new GameState();
        bowState.Apply(new S.UserInformation { ObjectID = 2, HP = 100, Class = MirClass.Warrior, Inventory = new UserItem[86], Equipment = new UserItem[14], QuestInventory = [] });
        var bow = Gear(ItemType.Weapon, RequiredClass.Archer); bow.Info.Name = "木弓"; bow.Identified = true; bow.EquipmentQuality = EquipmentGrade.Normal;
        bowState.User!.Inventory[10] = bow;
        var bowPreferences = new ClientPreferences { AutoSell = true, RecycleOtherClassEquipment = true, RecycleEquipmentQualityProtection = false };
        check(ClientAutoSell.Allowed(bowState, bowPreferences, bow) && ClientAutoSell.Next(bowState, bowPreferences, new HashSet<ulong>()) == bow,
            "非弓手角色没有将弓加入自动回收候选");
        var qualityState = new GameState();
        qualityState.Apply(new S.UserInformation { ObjectID = 3, HP = 100, Class = MirClass.Warrior, Inventory = new UserItem[86], Equipment = new UserItem[14], QuestInventory = [] });
        var qualityGear = Gear(ItemType.Helmet, RequiredClass.Archer);
        qualityGear.EquipmentQuality = EquipmentGrade.Excellent; qualityGear.QualityAffix = EquipmentQualityAffix.Scaled;
        qualityGear.AddedStats.Add(EquipmentAppraisal.Bonuses(qualityGear)); qualityState.User!.Inventory[10] = qualityGear;
        var qualityPreferences = new ClientPreferences { AutoSell = true, RecycleOtherClassEquipment = true,
            RecycleEquipmentQualityProtection = true, RecycleEquipmentProtectAboveQuality = EquipmentGrade.Supreme };
        check(ClientAutoSell.Allowed(qualityState, qualityPreferences, qualityGear) &&
            ClientAutoSell.Next(qualityState, qualityPreferences, new HashSet<ulong>()) == qualityGear,
            "已鉴定品质装备仅因品质加成存入AddedStats而被自动回收保护拦截");
        qualityGear.AddedStats[Stat.MaxDC]++;
        check(!ClientAutoSell.Allowed(qualityState, qualityPreferences, qualityGear), "回收检查把真实强化误当作品质固有加成放行");
        item.Info.Stats[Stat.MaxDC] = 15; check(!Allowed(), "职业综合评分更高仍回收"); item.Info.Stats[Stat.MaxDC] = 6;
        item.Info.Stats[Stat.Accuracy] = 1; check(Allowed(), "少量附属属性阻止回收明显较低评分装备");
        item.Info.Stats[Stat.Accuracy] = 20; check(!Allowed(), "忽略足以弥补主属性差距的准确加成"); item.Info.Stats[Stat.Accuracy] = 0;
        state.User.Equipment[0] = Gear(ItemType.Weapon, RequiredClass.Warrior); check(!Allowed(), "相同属性装备被条件回收");
        state.User.Equipment[0] = null; check(!Allowed(), "空装备槽被当作淘汰装备"); state.User.Equipment[0] = worn;
        worn.CurrentDura = 0; check(Allowed(), "已穿装备损坏后不再回收修复潜力更低的装备"); worn.CurrentDura = worn.MaxDura;
        prefs.RecycleWeakerEquipment = false; check(!Allowed(), "关闭低属性选项后仍生效");
        item.Info.RequiredClass = RequiredClass.None; check(!Allowed(), "通用装备被非本职业条件回收");
        item.Info.RequiredClass = RequiredClass.Wizard; check(Allowed(), "非人物/英雄职业装备没有被选择");
        item.EquipmentQuality = EquipmentGrade.Legacy; item.Identified = false;
        check(Allowed(), "旧版Legacy装备被无关的鉴定标志拦截");
        item.Info.Type = ItemType.Torch;
        check(Allowed(), "不参与品质鉴定的职业装备被排除");
        item.Info.Type = ItemType.Weapon; item.EquipmentQuality = EquipmentGrade.Normal; item.Identified = true;
        prefs.RecycleEquipmentProtectAboveQuality = EquipmentGrade.Superior;
        item.EquipmentQuality = EquipmentGrade.Fine; item.Identified = true;
        check(Allowed(), "品质低于所选上限的非本职业装备未回收");
        item.EquipmentQuality = EquipmentGrade.Excellent;
        check(!Allowed(), "高于保留品质的非本职业装备被回收");
        prefs.RecycleEquipmentProtectAboveQuality = EquipmentGrade.Fine; item.EquipmentQuality = EquipmentGrade.Normal;
        item.EquipmentQuality = EquipmentGrade.Supreme; check(!Allowed(), "启用品质保护后回收了高品质装备");
        prefs.RecycleEquipmentQualityProtection = false; check(Allowed(), "关闭品质保护后仍拦截高品质装备");
        prefs.RecycleEquipmentQualityProtection = true; item.EquipmentQuality = EquipmentGrade.Normal;
        prefs.RecycleOtherClassEquipment = false; check(!Allowed(), "关闭非本职业选项后仍生效"); prefs.RecycleOtherClassEquipment = true;
        foreach (var grade in new[] { EquipmentGrade.Normal, EquipmentGrade.Supreme })
        { item.EquipmentQuality = grade; item.Identified = false; check(!Allowed(), "新增条件自动回收未鉴定装备"); }
        item.Identified = true; check(!Allowed(), "新增条件回收已鉴定高品质装备"); item.EquipmentQuality = EquipmentGrade.Normal;
        item.SoulBoundId = 10; check(!Allowed(), "条件回收绑定装备"); item.SoulBoundId = -1;
        item.AddedStats[Stat.MaxDC] = 1; check(!Allowed(), "条件回收强化装备"); item.AddedStats.Clear();
        item.Info.Unique = SpecialItemMode.Teleport; check(!Allowed(), "条件回收特殊效果装备"); item.Info.Unique = SpecialItemMode.None;
        state.EquipmentSets.Sets = [new() { Id = 1, Items = [item.ItemIndex] }]; check(!Allowed(), "条件回收套装部件"); state.EquipmentSets.Sets = [];
        state.User.HasHero = true; check(!Allowed(), "英雄职业尚未知时销毁装备");
        state.Apply(new S.ManageHeroes { CurrentHero = new ClientHeroInformation { Index = 2, Class = MirClass.Wizard } });
        check(!Allowed(), "非本职业条件误回收当前英雄可用装备");
        prefs.RecycleWeakerEquipment = true; check(!Allowed(), "英雄装备未知时按人物装备推断淘汰");
        var heroEquipment = new UserItem[14]; heroEquipment[0] = Gear(ItemType.Weapon, RequiredClass.Wizard, 5, 10);
        state.Apply(new S.HeroInformation { Class = MirClass.Wizard, Equipment = heroEquipment, Inventory = [], QuestInventory = [] });
        check(Allowed(), "英雄已有更好装备时仍不选择淘汰装备");
        state.Apply(new S.ManageHeroes { CurrentHero = null }); prefs.RecycleWeakerEquipment = false;
        check(Allowed(), "已无当前英雄时仍使用残留英雄资料阻止非本职业回收"); prefs.RecycleWeakerEquipment = true;
        item.Info.RequiredClass = RequiredClass.Warrior; item.Info.Type = ItemType.Ring;
        state.User.Equipment[(int)EquipmentSlot.RingL] = Gear(ItemType.Ring, RequiredClass.Warrior, 5, 10);
        check(!Allowed(), "戒指空槽仍回收");
        state.User.Equipment[(int)EquipmentSlot.RingR] = Gear(ItemType.Ring, RequiredClass.Warrior, 1, 4); check(!Allowed(), "戒指仍可替换较弱的一侧却被回收");
        state.User.Equipment[(int)EquipmentSlot.RingR] = Gear(ItemType.Ring, RequiredClass.Warrior, 5, 10);
        // 移除英雄只读信息，双槽判断使用新角色状态。
        var clean = new GameState(); clean.Apply(new S.UserInformation { ObjectID = 1, HP = 100, Class = MirClass.Warrior, Inventory = state.User.Inventory, Equipment = state.User.Equipment, QuestInventory = [] });
        check(ClientAutoSell.Allowed(clean, prefs, item), "两侧均更好时没有回收普通戒指");
        var explicitState = new GameState();
        explicitState.Apply(new S.UserInformation { ObjectID = 4, HP = 100, Class = MirClass.Warrior, Inventory = new UserItem[86], Equipment = new UserItem[14], QuestInventory = [] });
        var wooden = Gear(ItemType.Weapon, RequiredClass.Warrior); wooden.Info.Name = "木剑"; explicitState.User!.Inventory[6] = wooden;
        var explicitPreferences = new ClientPreferences { AutoSell = true, RecycleWeakerEquipment = true, RecycleOtherClassEquipment = true };
        explicitPreferences.ItemRules[ItemNames.RuleKey(wooden.Info.Name)] = ItemActions.Recycle;
        foreach (var threshold in Enum.GetValues<EquipmentGrade>().Where(grade => grade != EquipmentGrade.Legacy))
        foreach (var grade in Enum.GetValues<EquipmentGrade>().Where(grade => grade != EquipmentGrade.Legacy))
        {
            explicitPreferences.RecycleEquipmentProtectAboveQuality = threshold; wooden.EquipmentQuality = grade;
            check(ClientAutoSell.Allowed(explicitState, explicitPreferences, wooden) == (grade <= threshold), "指定木剑名单覆盖品质保护或错误地包含等于档位的装备");
            check((ClientAutoSell.Next(explicitState, explicitPreferences, new HashSet<ulong>()) != null) == (grade <= threshold), "自动扫描未遵守指定木剑的品质门槛");
        }
        explicitPreferences.RecycleEquipmentQualityProtection = false;
        check(ClientAutoSell.Allowed(explicitState, explicitPreferences, wooden), "关闭保护后指定木剑仍被品质门槛拦截");
        PurposeTags(check);
        var saved = JsonSerializer.Deserialize<ClientPreferences>(JsonSerializer.Serialize(prefs))!;
        check(saved.AutoSell && saved.RecycleWeakerEquipment && saved.RecycleOtherClassEquipment && saved.RecycleEquipmentQualityProtection, "装备回收选项未持久保存");
        check(!new ClientPreferences().RecycleWeakerEquipment && !new ClientPreferences().RecycleOtherClassEquipment && new ClientPreferences().RecycleEquipmentQualityProtection, "装备回收选项默认状态错误");
        var migrated = JsonSerializer.Deserialize<ClientPreferences>("{\"RecycleEquipmentBelowQuality\":3}")!;
        check(migrated.RecycleEquipmentQualityProtection && migrated.RecycleEquipmentProtectAboveQuality == EquipmentGrade.Superior,
            "旧版品质上限设置没有迁移为高品质保护档位");
    }
    private static void PurposeTags(Action<bool, string> check)
    {
        var state = new GameState(); state.Apply(new S.UserInformation { ObjectID = 91, HP = 100, Class = MirClass.Wizard, Inventory = new UserItem[80], Equipment = new UserItem[14], QuestInventory = [] });
        var prefs = new ClientPreferences { AutoSell = true, RecycleOtherClassEquipment = true, RecycleWeakerEquipment = true, RecycleEquipmentQualityProtection = false };
        var sword = new UserItem(new ItemInfo { Index = 248, Name = "屠龙", Type = ItemType.Weapon, Shape = 29, Image = 83, RequiredClass = RequiredClass.None,
            Price = 10000, Stats = new() { [Stat.MinDC] = 5, [Stat.MaxDC] = 35 } }) { UniqueID = 91, Identified = true, EquipmentQuality = EquipmentGrade.Normal };
        state.User!.Inventory[6] = sword;
        check(EquipmentRoles.AutomationClass(sword.Info) == RequiredClass.Warrior && ClientAutoSell.Next(state, prefs, new HashSet<ulong>()) == sword, "法师没有回收通用穿戴的战士武器屠龙");
        sword.Info.Name = "巨斧"; sword.Info.Shape = 16;
        check(ClientAutoSell.Allowed(state, prefs, sword) && sword.Info.RequiredClass == RequiredClass.None, "炼狱用途标签改变穿戴许可或未参加回收");
        prefs.RecycleOtherClassEquipment = false; check(!ClientAutoSell.Allowed(state, prefs, sword), "仅低属性选项绕过空槽保护"); prefs.RecycleOtherClassEquipment = true;
        state.User.Class = MirClass.Warrior; check(!ClientAutoSell.Allowed(state, prefs, sword), "战士自身可用的炼狱被非职业回收"); state.User.Class = MirClass.Wizard;
        state.User.HasHero = true; check(!ClientAutoSell.Allowed(state, prefs, sword), "未知英雄职业时按用途回收");
        state.Apply(new S.ManageHeroes { CurrentHero = new ClientHeroInformation { Index = 9, Class = MirClass.Warrior } });
        check(!ClientAutoSell.Allowed(state, prefs, sword), "忽略战士英雄的炼狱用途");
        state.Apply(new S.ManageHeroes { CurrentHero = null });
        sword.Info.Stats[Stat.MaxMC] = 6; check(EquipmentRoles.AutomationClass(sword.Info) == RequiredClass.None && !ClientAutoSell.Allowed(state, prefs, sword), "同名魔法自定义武器被硬套战士用途"); sword.Info.Stats[Stat.MaxMC] = 0;
        sword.Info.Name = "自定宝刀"; check(!ClientAutoSell.Allowed(state, prefs, sword), "未知通用武器按相同造型被误归类");
        sword.Info.Name = "木剑"; sword.Info.Shape = 0; check(EquipmentRoles.AutomationClass(sword.Info) == RequiredClass.None, "新手通用木剑被强制分类");
        sword.Info.Name = "霸者之刃"; sword.Info.Shape = 53; sword.Info.Stats[Stat.MaxMC] = 7; sword.Info.Stats[Stat.MaxSC] = 8;
        check(EquipmentRoles.AutomationClass(sword.Info) == RequiredClass.None, "三修霸者之刃被归为单一职业");
        sword.Info.Name = "骨玉权杖"; sword.Info.Shape = 22; sword.Info.Stats[Stat.MaxSC] = 0;
        check(EquipmentRoles.AutomationClass(sword.Info) == RequiredClass.Wizard && !ClientAutoSell.Allowed(state, prefs, sword), "魔法用途没有保留法师武器");
        state.User.Class = MirClass.Warrior; check(ClientAutoSell.Allowed(state, prefs, sword), "战士没有回收通用穿戴的魔法武器");
        sword.Info.Name = "龙纹剑"; sword.Info.Shape = 31; sword.Info.Stats[Stat.MaxMC] = 0; sword.Info.Stats[Stat.MaxSC] = 6;
        check(EquipmentRoles.AutomationClass(sword.Info) == RequiredClass.Taoist && ClientAutoSell.Allowed(state, prefs, sword), "道术武器未按用途参与回收");
        sword.Identified = false; check(!ClientAutoSell.Allowed(state, prefs, sword), "用途标签绕过未鉴定保护"); sword.Identified = true;
        sword.Info.RequiredClass = RequiredClass.Warrior;
        check(EquipmentRoles.AutomationClass(sword.Info) == RequiredClass.Warrior && !ClientAutoSell.Allowed(state, prefs, sword), "明确穿戴职业没有优先于用途标签");
    }

}
