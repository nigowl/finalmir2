using S = ServerPackets;
namespace Crystal.Native;

public sealed partial class GameState
{
    private readonly Dictionary<(MirGridType Grid, ulong Id), string> itemFailures = [];
    private string ItemFailure(MirGridType grid, ulong id, string fallback)
    {
        if (!itemFailures.Remove((grid, id), out var reason)) return fallback;
        return reason;
    }
    private void RememberItemFailure(S.ItemActionFailure failure)
    {
        // 说明包只关联随后原回执，不能独自解锁或改动任何物品。
        if (itemFailures.Count >= 64) itemFailures.Clear();
        if (!string.IsNullOrWhiteSpace(failure.Reason)) itemFailures[(failure.Grid, failure.UniqueID)] = failure.Reason;
    }
}
