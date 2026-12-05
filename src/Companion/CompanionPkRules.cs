using Crystal.Native;
using Mir2.Companions;
using S = ServerPackets;

namespace Mir2.Companion;

public enum CompanionPkDecision { Observe, Fight, Retreat }

public static class CompanionPkRules
{
    public static bool Friendly(GameState state, Actor target) => target.Id == state.User?.ObjectID ||
        state.GroupMembers.Contains(target.Name) || target.GuildName.Length > 0 && target.GuildName == state.User?.GuildName;

    public static (CompanionPkDecision Decision, double? Ratio) Assess(GameState state, Personality traits, Actor target,
        S.PlayerInspect? inspection, bool attacked, bool proactive, long recentDamage = 0)
    {
        if (state.User is not { } user || target.Kind != ObjectType.Player || target.Dead || target.Hidden || Friendly(state, target))
            return (CompanionPkDecision.Observe, null);
        var maximum = Math.Max(1, state.CalculateStats()[Stat.HP]);
        if (user.HP < maximum * Math.Clamp(.6 - traits.Risk / 250d, .3, .6) || recentDamage >= user.HP * .45)
            return (CompanionPkDecision.Retreat, null);
        if (inspection == null || inspection.IsHero || inspection.Name != target.Name || inspection.Level == 0 ||
            inspection.Equipment == null || inspection.Equipment.Any(item => item != null && item.Info == null))
            return (attacked ? CompanionPkDecision.Retreat : CompanionPkDecision.Observe, null);
        var ratio = Power(user.Level, user.Class, user.Equipment) / Power(inspection.Level, inspection.Class, inspection.Equipment) *
            Math.Sqrt(Math.Max(.05, user.HP / (double)maximum) / Math.Max(.05, target.Health / 100d));
        if (target.MaximumHealth is > 0) ratio *= Math.Sqrt(maximum / (double)target.MaximumHealth.Value);
        var minimum = proactive ? 1.15 + (50 - traits.Risk) / 200d : .8;
        return (ratio >= minimum ? CompanionPkDecision.Fight : attacked || !proactive ? CompanionPkDecision.Retreat : CompanionPkDecision.Observe, ratio);
    }

    private static double Power(int level, MirClass role, UserItem?[] equipment)
    {
        double gear = 0;
        foreach (var item in equipment)
        {
            if (item?.Info == null || item.CurrentDura == 0 || !item.Info.IsEquipment || item.Info.Type is ItemType.Torch or ItemType.Amulet or ItemType.Mount) continue;
            var visible = item;
            // 查看装备只能用已公开属性，不能按未鉴定的隐藏加成挑选对手。
            if (EquipmentAppraisal.Pending(item)) { visible = item.Clone(); visible.AddedStats.Clear(); }
            gear += Math.Max(0, CompanionInventoryRules.EquipmentValue(visible, role, role is MirClass.Wizard or MirClass.Taoist or MirClass.Archer));
        }
        return (level + 10d) * (level + 10d) + gear * 15;
    }
}
