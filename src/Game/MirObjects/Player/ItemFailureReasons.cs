using S = ServerPackets;
namespace Server.MirObjects;

public partial class PlayerObject
{
    public bool ItemFailureReasons { get; set; }
    public void ExplainItemFailure(MirGridType grid, ulong id, string reason)
    {
        if (ItemFailureReasons) Enqueue(new S.ItemActionFailure { Grid = grid, UniqueID = id, Reason = reason });
        else ReceiveChat(reason, ChatType.Hint);
    }
}
