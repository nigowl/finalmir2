using Crystal.Native;
using C = ClientPackets;
using S = ServerPackets;

namespace Mir2.Companion;

public sealed partial class CompanionSession
{
    private uint pkInspectTarget;
    private S.PlayerInspect? pkInspection;
    private long pkInspectedAt, pkInspectSent, nextPkInspect, pkRetreatUntil, pkDamageAt, pkDamage;
    private bool pkInformation;
    private readonly Dictionary<uint, long> avoidedPk = new();
    private uint pendingDuelInspection;
    private long pendingDuelInspectUntil;

    private void ObservePkPacket(Packet packet, int previousHp)
    {
        var now = Environment.TickCount64;
        if (packet is S.PlayerInspect inspect && !inspect.IsHero && state.Actors.GetValueOrDefault(pkInspectTarget)?.Name == inspect.Name)
        {
            foreach (var item in inspect.Equipment) if (item != null) state.Bind(item);
            pkInspection = inspect; pkInspectedAt = now;
        }
        if (packet is S.HealthChanged && state.User is { } user && user.HP < previousHp)
        {
            if (now - pkDamageAt > 3000) { pkDamageAt = now; pkDamage = 0; }
            pkDamage += (long)previousHp - user.HP;
        }
        if (packet is S.MapChanged or S.MapInformation or S.Death)
        {
            pkInspection = null; pkInspectTarget = pendingDuelInspection = aggressor = duel = 0;
            aggressorUntil = duelUntil = pkRetreatUntil = pkDamageAt = pkDamage = 0; avoidedPk.Clear();
        }
    }

    private S.PlayerInspect? PkInspection(Actor target, long now) => pkInspectTarget == target.Id && now - pkInspectedAt < 10000 ? pkInspection : null;
    private async Task InspectPk(Actor target, long now)
    {
        if (PkInspection(target, now) != null || now < nextPkInspect) return;
        pkInspectTarget = target.Id; pkInspection = null; pkInspectSent = now; nextPkInspect = now + 2000;
        await connection.Send(new C.Inspect { ObjectID = target.Id });
    }

    private async Task<bool> HandlePk(long now, bool defensiveOnly = false)
    {
        if (Knowledge is not { } knowledge || state.User is not { } user || state.Me?.Dead != false ||
            pendingAsset != null || state.Trading || state.StorageActive || Paused || retiring) return false;
        var allowed = knowledge.AllowPk && !knowledge.NoFight && !knowledge.InSafeZone && Profile.PkMode != "avoid";
        if (pkInformation != allowed)
        { pkInformation = allowed; await connection.Send(new C.AutomaticCombatRequest { Enabled = allowed }); }
        var opponent = now < aggressorUntil ? state.Actors.GetValueOrDefault(aggressor) :
            Profile.PkMode == "duel" && now < duelUntil ? state.Actors.GetValueOrDefault(duel) : null;
        var attacked = opponent != null && opponent.Id == aggressor && now < aggressorUntil;
        if (opponent is { Dead:true } or { Hidden:true } || opponent != null && CompanionPkRules.Friendly(state, opponent)) opponent = null;
        if (defensiveOnly && opponent == null) return false;
        if (knowledge.InSafeZone || knowledge.NoFight) opponent = null;
        if (opponent != null && (!allowed || now < pkRetreatUntil)) return await RetreatPk(opponent, now);
        var proactive = opponent == null && allowed && Profile.PkMode == "aggressive" && !defensiveOnly && !Funding;
        if (proactive && attackMode != AttackMode.Group) return await PkMode(AttackMode.Group, now);
        if (proactive)
            opponent = state.Actors.Values.Where(actor => actor.Kind == ObjectType.Player && !actor.Dead && !actor.Hidden &&
                !CompanionPkRules.Friendly(state, actor) && Distance(user.Location, actor.Location) <= 7 &&
                avoidedPk.GetValueOrDefault(actor.Id) <= now && state.AutomaticCombatInfo(actor.Id, now)?.CanAttack == true)
                .OrderBy(actor => actor.Health).ThenBy(actor => Distance(user.Location, actor.Location)).FirstOrDefault();
        if (opponent == null || Distance(user.Location, opponent.Location) > 7)
        {
            if (!defensiveOnly && !proactive && attackMode != AttackMode.Peace) return await PkMode(AttackMode.Peace, now);
            return false;
        }
        await InspectPk(opponent, now);
        var assessment = CompanionPkRules.Assess(state, Profile.Traits, opponent, PkInspection(opponent, now), attacked, proactive,
            now - pkDamageAt <= 3000 ? pkDamage : 0);
        if (assessment.Decision == CompanionPkDecision.Retreat) return await RetreatPk(opponent, now);
        if (assessment.Decision == CompanionPkDecision.Observe)
        {
            if (assessment.Ratio == null && now - pkInspectSent < 2500) { nextAction = now + 250; return true; }
            if (avoidedPk.Count >= 32) avoidedPk.Remove(avoidedPk.MinBy(pair => pair.Value).Key);
            avoidedPk[opponent.Id] = now + 30000; return false;
        }
        var mode = attacked ? AttackMode.RedBrown : AttackMode.Group;
        if (attackMode != mode) return await PkMode(mode, now);
        if (state.AutomaticCombatInfo(opponent.Id, now)?.CanAttack != true) { nextAction = now + 250; return true; }
        await Status("对抗中", (attacked ? "评估后反击：" : proactive ? "评估后主动对抗：" : "评估后进行限时切磋：") + opponent.Name);
        return await Attack(opponent, now, state.CalculateStats());
    }

    private async Task<bool> PkMode(AttackMode mode, long now)
    { await connection.Send(new C.ChangeAMode { Mode = mode }); nextAction = now + 150; return true; }

    private async Task<bool> RetreatPk(Actor opponent, long now)
    {
        if (now >= pkRetreatUntil) pkRetreatUntil = now + 5000;
        var threats = state.Actors.Values.Where(actor => actor.Id == opponent.Id || actor.Kind == ObjectType.Player && state.RecentAttacker(actor.Id, now))
            .Where(actor => !actor.Dead && !actor.Hidden).Select(actor => actor.Location).ToArray();
        var occupied = state.Actors.Values.Where(actor => actor.Id != state.User!.ObjectID && !actor.Dead && !actor.Hidden && actor.Kind is not (ObjectType.Item or ObjectType.Spell))
            .Select(actor => actor.Location).ToHashSet();
        foreach (var exit in Knowledge!.Exits) occupied.Add(new(exit.X, exit.Y));
        var point = CompanionSafety.Retreat(state.User!.Location, threats, Walkable, occupied);
        await Status("撤退中", "对方实力、当前生命或实际承伤不适合继续对抗，优先脱离：" + opponent.Name);
        if (point != null && await MoveTo(point.Value, run:true)) return true;
        nextAction = now + 250; return true;
    }
}
