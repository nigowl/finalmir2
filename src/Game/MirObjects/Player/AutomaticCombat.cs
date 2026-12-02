using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private bool automaticCombatEnabled;
    private long nextAutomaticCombat;

    public void SetAutomaticCombatInformation(bool enabled)
    {
        if (automaticCombatEnabled == enabled) return;
        automaticCombatEnabled = enabled; nextAutomaticCombat = 0;
    }

    public AutomaticCombatTarget ReadAutomaticCombatTarget(MapObject target)
    {
        var controller = CombatController(target);
        var owner = target is MonsterObject ? CombatController(target.EXPOwner) : null;
        return new(target.ObjectID, controller is PlayerObject ? controller.ObjectID : 0,
            !Dead && target != this && !target.Dead && !target.Hidden && target.CurrentMap == CurrentMap && target.IsAttackTarget(this),
            target is MonsterObject && owner != null && owner != this && !owner.Dead && target.EXPOwnerTime > Envir.Time && !IsMember(owner));
    }

    private static MapObject CombatController(MapObject target)
    {
        for (var i = 0; target != null && i < 4; i++)
        {
            var parent = target is HeroObject hero ? hero.Owner : target is MonsterObject monster ? monster.Master : null;
            if (parent == null || parent == target) return target;
            target = parent;
        }
        return target;
    }

    private void ProcessAutomaticCombatInformation()
    {
        if (!automaticCombatEnabled || CurrentMap == null || Envir.Time < nextAutomaticCombat) return;
        nextAutomaticCombat = Envir.Time + 500;
        var targets = new List<MapObject>();
        for (var y = Math.Max(0, CurrentLocation.Y - Globals.DataRange); y <= Math.Min(CurrentMap.Height - 1, CurrentLocation.Y + Globals.DataRange); y++)
        for (var x = Math.Max(0, CurrentLocation.X - Globals.DataRange); x <= Math.Min(CurrentMap.Width - 1, CurrentLocation.X + Globals.DataRange); x++)
        {
            var cell = CurrentMap.GetCell(x, y);
            if (cell.Objects == null) continue;
            foreach (var target in cell.Objects)
                if (target != this && !target.Dead && !target.Hidden && target is HumanObject or MonsterObject) targets.Add(target);
        }
        Enqueue(new S.AutomaticCombatTargets { MapIndex = CurrentMapIndex, Targets = targets
            .OrderBy(target => Functions.MaxDistance(CurrentLocation, target.CurrentLocation)).ThenBy(target => target.ObjectID)
            .Take(S.AutomaticCombatTargets.Limit).Select(ReadAutomaticCombatTarget).ToList() });
    }
}
