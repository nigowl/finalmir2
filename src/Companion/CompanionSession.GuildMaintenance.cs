using Mir2.Companions;
using C = ClientPackets;

namespace Mir2.Companion;

public sealed partial class CompanionSession
{
    private string maintenanceGuild = "";
    private KnownGuildMaintenance? pendingGuildMaintenance;
    private long nextGuildMaintenance, guildMaintenanceSent, nextGuildMaintenanceRead;
    private bool guildMaintenancePaused;

    private async Task<bool> MaintainGuild(long now)
    {
        if (!state.InGuild || state.Guild?.MyRankId != 0 || Profile.Guilds.Mode == "off" || state.Trading || state.StorageActive || pendingNpc != 0 ||
            Knowledge?.Guild?.Maintenance is not { } plan || plan.Guild != state.Guild.GuildName) return false;
        if (maintenanceGuild != plan.Guild)
        { maintenanceGuild = plan.Guild; pendingGuildMaintenance = null; guildMaintenancePaused = false; nextGuildMaintenance = 0; }
        if (state.GuildMembersDirty || state.GuildNoticeDirty)
        {
            if (now < nextGuildMaintenanceRead) return false;
            nextGuildMaintenanceRead = now + 1000;
            if (state.GuildMembersDirty) await connection.Send(new C.RequestGuildInfo { Type = 1 });
            if (state.GuildNoticeDirty) await connection.Send(new C.RequestGuildInfo { Type = 0 });
            return true;
        }
        if (pendingGuildMaintenance is { } pending)
        {
            var applied = pending.Template.Length > 0 ? TemplateApplied(pending.Template) : pending.Notice.Length > 0 ?
                state.GuildNotice.SequenceEqual(pending.Notice) : !state.GuildRanks.SelectMany(rank => rank.Members).Any(member => member.Name == pending.Remove[0]);
            if (applied) pendingGuildMaintenance = null;
            else if (now - guildMaintenanceSent > 10000)
            {
                guildMaintenancePaused = true; pendingGuildMaintenance = null;
                await report(new("guild", Profile.Id, "维护暂停", "行会维护回执未知，本次会话不重试，请核对职位、公告或成员。"));
            }
            return false;
        }
        if (guildMaintenancePaused || now < nextGuildMaintenance) return false;
        nextGuildMaintenance = now + 60000;
        Packet? action = null;
        if (plan.Template.Length > 0 && Mir2.GuildRankTemplates.Find(plan.Template) != null)
        { plan = plan with { Notice = [], Remove = [] }; action = new C.Chat { Message = "@GUILDAUTOTEMPLATE " + plan.Template }; }
        else if (plan.Notice.Length > 0 && !state.GuildNotice.SequenceEqual(plan.Notice))
        { plan = plan with { Template = "", Remove = [] }; action = new C.Chat { Message = "@GUILDDAILY " + (plan.Notice[3].Contains("已报名") ? "0" : plan.Notice[3].Contains("等待") ? "1" : "2") }; }
        else if (plan.Remove.FirstOrDefault() is { } name && state.GuildRanks.Any(rank => rank.Index != 0 && (rank.Options & ~GuildRankOptions.CanStoreItem) == 0 && rank.Members.Any(member => member.Name == name && !member.Online)))
        { plan = plan with { Template = "", Notice = [], Remove = [name] }; action = new C.Chat { Message = "@GUILDCLEAN " + name }; }
        if (action == null) return false;
        pendingGuildMaintenance = plan; guildMaintenanceSent = now;
        await connection.Send(action);
        await report(new("guild", Profile.Id, "会长维护", plan.Template.Length > 0 ? "设置默认职位及仓库权限" : plan.Notice.Length > 0 ? "更新行会日常公告" : "清理离线满30天的普通成员", string.Join('、', plan.Remove)));
        return true;
    }

    private bool TemplateApplied(string key) => Mir2.GuildRankTemplates.Find(key) is { } template && state.GuildRanks.Count == template.Ranks.Length &&
        template.Ranks.Select((name, index) => state.GuildRanks.Any(rank => rank.Index == index && rank.Name == name && rank.Options == Mir2.GuildRankTemplates.Permissions(index))).All(match => match);
}
