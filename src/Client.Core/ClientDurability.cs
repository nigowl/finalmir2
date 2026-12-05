namespace Crystal.Native;

public sealed class ClientDurability
{
    private uint character;
    private long nextReminder;

    public static bool Low(UserItem item) => item?.Info is { IsEquipment: true, Durability: > 0 } info &&
        info.Type != ItemType.Mount && !MagicBloodStone.IsStone(info) && item.MaxDura > 0 && item.CurrentDura * 5L <= item.MaxDura;

    public static string Colour(UserItem item) => item.MaxDura == 0 ? "ffffff" : (item.CurrentDura * 100L / item.MaxDura) switch
    {
        >= 75 => "70d990", >= 50 => "b9d86a", > 20 => "ebc25b", > 0 => "ef8854", _ => "ff5555"
    };

    public string? Next(GameState state, long now)
    {
        if (state.User == null) { character = 0; nextReminder = 0; return null; }
        if (character != state.User.RealId) { character = state.User.RealId; nextReminder = 0; }
        var sections = new List<string>();
        void Add(string subject, UserItem[] equipment)
        {
            var names = equipment.Where(Low).GroupBy(item => item.Info.FriendlyName)
                .Select(group => group.Key + (group.Count() > 1 ? $"×{group.Count()}" : ""));
            if (names.Any()) sections.Add(subject + "：" + string.Join("、", names));
        }
        Add("角色", state.User.Equipment);
        if (state.ActiveHero != null && state.Hero is { HP: > 0 } hero && state.HeroState == HeroSpawnState.Summoned) Add("英雄", hero.Equipment);
        if (sections.Count == 0) { nextReminder = 0; return null; }
        if (state.Me?.Dead != false || now < nextReminder) return null;
        nextReminder = now + 60000;
        return "装备耐久已不超过20%，请及时修理。" + string.Join("；", sections);
    }
}
