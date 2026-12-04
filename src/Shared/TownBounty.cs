public static class TownBounty
{
    public const string Prefix = "土城悬赏·";
    public const int OfferCount = 10, LifetimeSeconds = 24 * 60 * 60;
    public static readonly string[] Difficulties = ["容易", "普通", "凶险"];
    public static readonly int[] OfferCounts = [5, 3, 2];
    public static bool Is(string group) => Difficulties.Any(difficulty => group == Prefix + difficulty);
    public static DateTime Deadline(DateTime started) => started.AddSeconds(LifetimeSeconds);
}

public readonly record struct BountyOffer(long Serial, int QuestIndex);
