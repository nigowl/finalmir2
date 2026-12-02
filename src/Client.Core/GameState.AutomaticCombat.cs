using S = ServerPackets;

namespace Crystal.Native;

public sealed partial class GameState
{
    private readonly Dictionary<uint, AutomaticCombatTarget> automaticCombatTargets = new();
    private readonly Dictionary<uint, long> recentAttackers = new();
    private long automaticCombatUpdated;

    public AutomaticCombatTarget? AutomaticCombatInfo(uint id, long now) => now - automaticCombatUpdated <= 1500 && automaticCombatTargets.TryGetValue(id, out var target) ? target : null;
    public bool RecentAttacker(uint id, long now) => recentAttackers.Any(pair => now - pair.Value <= 10000 &&
        (pair.Key == id || automaticCombatTargets.TryGetValue(pair.Key, out var target) && target.ControllerID == id));

    private void ObserveAutomaticCombat(Packet packet)
    {
        var now = Environment.TickCount64;
        if (packet is S.UserInformation and not S.HeroInformation or S.Disconnect or S.LogOutSuccess or S.ReturnToLogin or S.MapInformation or S.MapChanged or S.Death)
        { automaticCombatTargets.Clear(); recentAttackers.Clear(); automaticCombatUpdated = 0; }
        if (packet is S.AutomaticCombatTargets snapshot && snapshot.MapIndex == Map?.MapIndex)
        {
            automaticCombatTargets.Clear();
            foreach (var target in snapshot.Targets) if (target.ObjectID != 0) automaticCombatTargets[target.ObjectID] = target;
            automaticCombatUpdated = now;
        }
        var attacker = packet is S.Struck hit ? hit.AttackerID : packet is S.ObjectStruck heroHit && heroHit.ObjectID == Hero?.ObjectID ? heroHit.AttackerID : 0;
        if (attacker == 0) return;
        foreach (var id in recentAttackers.Where(pair => now - pair.Value > 10000).Select(pair => pair.Key).ToArray()) recentAttackers.Remove(id);
        if (recentAttackers.ContainsKey(attacker) || recentAttackers.Count < S.AutomaticCombatTargets.Limit) recentAttackers[attacker] = now;
    }
}
