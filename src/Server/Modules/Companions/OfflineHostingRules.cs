namespace Server.ConsoleHost;

public static class OfflineHostingRules
{
    public static bool HasSlot(int maxHosts, int activeHosts, int maxCompanions, int activeCompanions) =>
        maxHosts > 0 && activeHosts < maxHosts && activeCompanions < maxCompanions;

    public static DateTimeOffset Deadline(DateTimeOffset logout, DateTimeOffset savedUntil, int maxHours) =>
        savedUntil < logout.AddHours(Math.Clamp(maxHours, 1, 12)) ? savedUntil : logout.AddHours(Math.Clamp(maxHours, 1, 12));
}
