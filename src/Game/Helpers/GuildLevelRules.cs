namespace Server.Helpers;

public static class GuildLevelRules
{
    public const int Minimum = 1, Maximum = 9;
    public static byte Level(int level) => (byte)Math.Clamp(level, Minimum, Maximum);
    public static int Capacity(int level) => 5 << (Level(level) - 1);
    public static long NextExperience(int level) => Level(level) == Maximum ? 0 :
        level > 0 && level <= Settings.Guild_ExperienceList.Count ? Math.Max(1, Settings.Guild_ExperienceList[level - 1]) : 45000L << (Level(level) - 1);
}
