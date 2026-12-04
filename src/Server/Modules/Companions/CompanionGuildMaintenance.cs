using Mir2.Companions;
using Server.Helpers;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.ConsoleHost;

public static class CompanionGuildMaintenance
{
    public static KnownGuildMaintenance? Read(PlayerObject player, CompanionRecord record, bool allowPk)
    {
        var guild = player.MyGuild;
        if (guild == null || player.MyGuildRank?.Index != 0 || record.CharacterId != player.Info.Index ||
            record.Profile.Guilds.Mode == "off" || !CompanionGuildDevelopment.Active(record)) return null;
        var selected = Mir2.GuildRankTemplates.Find(record.Profile.Guilds.RankTemplate);
        var current = GuildRankTemplateRules.Current(guild);
        var template = !guild.IsAtWar() && selected != null && current != selected.Key && (GuildRankTemplateRules.IsLegacy(guild) || current.Length > 0) ? selected.Key : "";
        var notice = GuildMaintenanceRules.Notice(guild, record.Profile.Guilds.Siege ? allowPk ? 0 : 1 : 2);
        if (!player.MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeNotice) || !GuildMaintenanceRules.CanUpdateNotice(guild) || guild.Info.Notice.SequenceEqual(notice)) notice = [];
        var remove = guild.Ranks.SelectMany(rank => rank.Members).Where(member => GuildMaintenanceRules.CanRemove(guild, member))
            .OrderBy(member => member.LastLogin).ThenBy(member => member.Id).Take(1).Select(member => member.Name).ToArray();
        var name = guild.Name + (guild.Conquest == null ? "" : "[" + guild.Conquest.Info.Name + "]");
        return new(name, template, notice, remove);
    }

}
