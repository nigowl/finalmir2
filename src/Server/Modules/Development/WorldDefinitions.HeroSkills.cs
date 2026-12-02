namespace Server.ConsoleHost;

public sealed partial class WorldDefinitions
{
    // 只修复五职业英雄现有自动战斗与原被动实现覆盖的技能书，不放开尚未实现的技能。
    private static readonly HashSet<Spell> ImplementedHeroBooks =
    [
        Spell.BladeAvalanche, Spell.BlessedArmour, Spell.Blizzard, Spell.Concentration, Spell.CounterAttack, Spell.CrescentSlash,
        Spell.CrippleShot, Spell.CrossHalfMoon, Spell.Curse, Spell.DoubleShot, Spell.DoubleSlash, Spell.ElementalBarrier,
        Spell.ElementalShot, Spell.EnergyShield, Spell.FatalSword, Spell.Fencing, Spell.FireBall, Spell.FireBang,
        Spell.FireWall, Spell.FlameDisruptor, Spell.FlameField, Spell.FlamingSword, Spell.Focus, Spell.FrostCrunch,
        Spell.Fury, Spell.GreatFireBall, Spell.HalfMoon, Spell.Haste, Spell.Healing, Spell.HeavenlySword,
        Spell.HellFire, Spell.IceStorm, Spell.IceThrust, Spell.ImmortalSkin, Spell.LightBody, Spell.Lightning,
        Spell.MagicBooster, Spell.MagicShield, Spell.Meditation, Spell.MeteorStrike, Spell.Mirroring, Spell.NapalmShot,
        Spell.PetEnhancer, Spell.PoisonCloud, Spell.PoisonShot, Spell.PoisonSword, Spell.Poisoning, Spell.ProtectionField,
        Spell.Purification, Spell.Rage, Spell.Slaying, Spell.SoulFireBall, Spell.SoulShield, Spell.SpiritSword,
        Spell.StraightShot, Spell.SummonHolyDeva, Spell.SummonShinsu, Spell.SummonSkeleton, Spell.Thrusting, Spell.ThunderBolt,
        Spell.ThunderStorm, Spell.TwinDrakeBlade, Spell.UltimateEnhancer, Spell.VampireShot, Spell.Vampirism
    ];

    public int PrepareHeroSkillBooks()
    {
        var changed = World.ItemInfoList.Where(book => book.Type == ItemType.Book && book.Bind.HasFlag(BindMode.NoHero) &&
            ImplementedHeroBooks.Contains((Spell)book.Shape) && World.MagicInfoList.Any(magic => magic.Spell == (Spell)book.Shape)).ToArray();
        if (changed.Length == 0) return 0;
        var before = changed.Select(book => book.Bind).ToArray();
        Commit("hero-skill-books", () => { foreach (var book in changed) book.Bind &= ~BindMode.NoHero; },
            () => { for (var i = 0; i < changed.Length; i++) changed[i].Bind = before[i]; });
        return changed.Length;
    }
}
