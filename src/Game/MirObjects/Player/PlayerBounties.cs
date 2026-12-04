namespace Server.MirObjects;

public partial class PlayerObject
{
    public bool BountyBoardSubscribed;
    private long nextBountyRequest;

    public void AcceptBounty(ClientPackets.AcceptBounty request)
    {
        AcceptQuest(request.QuestIndex, request.Serial);
        Envir.Bounties?.Send(this);
    }

    public void RequestBountyBoard()
    {
        if (Envir.Time < nextBountyRequest) return;
        nextBountyRequest = Envir.Time + 1000;
        BountyBoardSubscribed = true;
        Envir.Bounties?.Expire(this);
        Envir.Bounties?.Send(this);
    }
}
