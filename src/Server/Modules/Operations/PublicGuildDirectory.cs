using Server.MirEnvir;

namespace Server.ConsoleHost;

public static class PublicGuildDirectory
{
    public static Mir2.GuildDirectory Read(int page)
    {
        const int pageSize = 8;
        var guilds = Envir.Main.Guilds.OrderBy(g => g.Name, StringComparer.Ordinal).ThenBy(g => g.Guildindex).ToArray();
        page = Math.Clamp(page, 0, Math.Max(0, (guilds.Length - 1) / pageSize));
        var entries = guilds.Skip(page * pageSize).Take(pageSize).Select(g =>
        {
            var recruiter = g.HasRoom() && !g.IsAtWar() ? g.GetOnlinePlayers()
                .Where(p => p.Node != null && Envir.Main.Players.Contains(p) && !p.Dead && p.MyGuildRank.Options.HasFlag(GuildRankOptions.CanRecruit))
                .OrderBy(p => p.Info.Index).Select(p => p.Name).FirstOrDefault() ?? "" : "";
            var capacity = g.Info.Level < Settings.Guild_MembercapList.Count ? Settings.Guild_MembercapList[g.Info.Level] : 0;
            return new Mir2.GuildListing(g.Guildindex, g.Name, g.Info.Level, g.Info.Membercount, capacity,
                g.Ranks.FirstOrDefault(r => r.Index == 0)?.Members.FirstOrDefault()?.Name ?? "", recruiter);
        }).ToArray();
        var costs = Settings.Guild_CreationCostList.Select(c => c.Item == null ? $"金币 {c.Amount:N0}" :
            c.Item.Type == ItemType.Ore ? $"{c.Item.FriendlyName}（纯度要求以管理员对话为准）" : $"{c.Item.FriendlyName} ×{c.Amount}").ToArray();
        return new(entries, guilds.Length, page, pageSize, Settings.Guild_RequiredLevel, costs);
    }
}
