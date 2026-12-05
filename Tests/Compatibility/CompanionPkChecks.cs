using Crystal.Native;
using Mir2.Companion;
using Mir2.Companions;
using S = ServerPackets;

internal static class CompanionPkChecks
{
    public static void Run(Action<bool, string> check)
    {
        var state = new GameState();
        state.Apply(new S.MapInformation { MapIndex = 1 });
        state.Apply(new S.BaseStatsInfo { Stats = new BaseStats(MirClass.Warrior) { Stats = [new(Stat.HP) { Base = 100 }, new(Stat.MP) { Base = 100 }] } });
        state.Apply(new S.UserInformation { ObjectID = 1, Name = "实力甲", Class = MirClass.Warrior, Level = 40, HP = 100, MP = 100,
            Location = new(10, 10), Inventory = new UserItem[80], Equipment = new UserItem[14], QuestInventory = [] });
        var target = new Actor { Id = 2, Kind = ObjectType.Player, Name = "实力乙", Class = MirClass.Warrior, Location = new(12, 10), Health = 100 };
        state.Actors[2] = target;
        var traits = new Personality();
        var inspect = new S.PlayerInspect { Name = target.Name, Class = target.Class, Level = 40, Equipment = new UserItem[14] };
        CompanionPkDecision Choice(S.PlayerInspect? observed, bool attacked = false, bool proactive = false, long damage = 0) =>
            CompanionPkRules.Assess(state, traits, target, observed, attacked, proactive, damage).Decision;
        check(Choice(null) == CompanionPkDecision.Observe && Choice(null, true) == CompanionPkDecision.Retreat, "未知实力仍盲目主动PK或硬反击");
        check(Choice(inspect, true) == CompanionPkDecision.Fight && Choice(inspect, false, true) == CompanionPkDecision.Observe, "同实力自卫或主动对抗门槛错误");
        inspect.Level = 20; check(Choice(inspect, false, true) == CompanionPkDecision.Fight, "明显占优仍不能主动对抗");
        inspect.Level = 60; check(Choice(inspect, true) == CompanionPkDecision.Retreat && Choice(inspect, false, true) == CompanionPkDecision.Observe, "面对强者不撤退或主动送死");
        inspect.Level = 40; target.MaximumHealth = 600; check(Choice(inspect, true) == CompanionPkDecision.Retreat, "没有考虑对方公开血量上限"); target.MaximumHealth = null;
        state.User!.HP = 20; inspect.Level = 10; check(Choice(inspect, true) == CompanionPkDecision.Retreat, "低血仍因等级占优继续PK"); state.User.HP = 100;
        check(Choice(inspect, true, false, 50) == CompanionPkDecision.Retreat, "实际短时承伤没有触发撤退");
        inspect.Name = "过期查看结果"; check(Choice(inspect) == CompanionPkDecision.Observe, "串用了其他玩家的查看结果"); inspect.Name = target.Name;
        state.GroupMembers.Add(target.Name); check(CompanionPkRules.Friendly(state, target) && Choice(inspect) == CompanionPkDecision.Observe, "主动攻击本组成员"); state.GroupMembers.Clear();
        state.User.GuildName = target.GuildName = "同会"; check(CompanionPkRules.Friendly(state, target), "没有保护同会成员"); state.User.GuildName = target.GuildName = "";
        var weapon = new UserItem(new ItemInfo { Type = ItemType.Weapon, Durability = 1000, Stats = new Stats { [Stat.MaxDC] = 2 } })
            { CurrentDura = 1000, EquipmentQuality = EquipmentGrade.Fine, Identified = false };
        inspect.Equipment[0] = weapon;
        var before = CompanionPkRules.Assess(state, traits, target, inspect, true, false).Ratio;
        weapon.AddedStats[Stat.MaxDC] = 10000;
        check(CompanionPkRules.Assess(state, traits, target, inspect, true, false).Ratio == before && weapon.AddedStats[Stat.MaxDC] == 10000, "读取隐藏品质或修改原装备来评估实力");
        weapon.Identified = true; check(CompanionPkRules.Assess(state, traits, target, inspect, true, false).Ratio < before, "已公开的强装备没有降低胜算判断");
        var now = Environment.TickCount64;
        state.Apply(new S.AutomaticCombatTargets { MapIndex = 1, Targets = [new(2, 2, true, false)] });
        state.User.Magics = [new ClientMagic { Spell = Spell.Thrusting }, new ClientMagic { Spell = Spell.FlamingSword }];
        var preferences = new ClientPreferences { SmartBattle = true, SmartThrusting = false };
        check(ClassSkillRules.Thrusting(state, preferences, target, true, now), "战士两格刺杀不支持玩家，或被就绪烈火阻断追击");
        check(ClassSkillRules.Melee(state, MirDirection.Right, Spell.Thrusting, true) == Spell.Thrusting, "两格刺杀被其他近战技能替换");
        target.Location = new(11, 10);
        check(ClassSkillRules.Next(state, preferences, target, false, now) == Spell.FlamingSword, "手动选择合法玩家不进行近战准备");
        state.User.Magics.Add(new ClientMagic { Spell = Spell.HalfMoon });
        state.Actors[3] = new Actor { Id = 3, Kind = ObjectType.Monster, Location = new(11, 9) };
        state.Actors[4] = new Actor { Id = 4, Kind = ObjectType.Monster, Location = new(11, 11) };
        check(ClassSkillRules.SmartMelee(state, MirDirection.Right) == Spell.None, "追砍玩家时被周围怪物切换为半月");
        state.User.Class = MirClass.Assassin; state.User.Magics = [new ClientMagic { Spell = Spell.DoubleSlash }];
        check(ClassSkillRules.Melee(state, MirDirection.Right, Spell.None, true) == Spell.DoubleSlash, "刺客PK未选择双龙刃单体连击");
        foreach (var role in new[] { MirClass.Wizard, MirClass.Taoist, MirClass.Archer })
        {
            state.User.Class = role; target.Location = new(15, 10);
            var spell = role == MirClass.Wizard ? Spell.ThunderBolt : role == MirClass.Taoist ? Spell.SoulFireBall : Spell.DoubleShot;
            state.User.Magics = [new ClientMagic { Spell = spell, Range = 9 }];
            if (role == MirClass.Taoist)
                state.User.Equipment[9] = new UserItem(new ItemInfo { Type = ItemType.Amulet, Shape = 0 }) { Count = 100 };
            check(ClassSkillRules.AttackMagic(state, preferences, target, now)?.Spell == spell, "远程职业没有选择已学PK单体技能：" + role);
        }
    }
}
