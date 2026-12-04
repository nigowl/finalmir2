namespace Crystal.Native;

public sealed partial class GameState
{
    public ServerPackets.BountyBoardState? BountyBoard;

    public string BountyText(ClientQuestInfo quest)
    {
        if (!TownBounty.Is(quest.Group)) return "";
        if (BountyBoard?.ActiveQuest == quest.Index && BountyBoard.DeadlineUtcTicks > 0)
            return $"\n悬赏截止：{new DateTime(BountyBoard.DeadlineUtcTicks, DateTimeKind.Utc).ToLocalTime():MM-dd HH:mm}（本机时间）\n须在接取后24小时内交付。";
        var offer = BountyBoard?.Offers.FirstOrDefault(offer => offer.QuestIndex == quest.Index);
        return offer is { Serial: > 0 } ? $"\n悬赏编号：{offer.Value.Serial}\n每张仅限1人接取，每人同时限1张，接取后24小时内交付。" : "\n这张悬赏已被接走，请刷新榜单。";
    }
}
