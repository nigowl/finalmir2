using C = ClientPackets;

namespace Mir2.Companion;

public sealed partial class CompanionSession
{
    private readonly Dictionary<string, (string Guild, long Expires)> guildApplicants = new(StringComparer.OrdinalIgnoreCase);

    private bool ReceiveGuildApplication(string sender, string text)
    {
        if (!state.InGuild || sender.Length == 0 || sender.Length > Globals.MaxCharacterNameLength ||
            !Mir2.GuildRecruitment.IsApplication(text, state.Guild!.GuildName)) return false;
        var now = Environment.TickCount64;
        foreach (var expired in guildApplicants.Where(pair => pair.Value.Expires <= now || pair.Value.Guild != state.Guild.GuildName).Select(pair => pair.Key).ToArray()) guildApplicants.Remove(expired);
        if (state.HasGuildPermission(GuildRankOptions.CanRecruit) && guildApplicants.Count < 16)
            guildApplicants.TryAdd(sender, (state.Guild.GuildName, now + 120000));
        return true;
    }

    private async Task<bool> InviteGuildApplicant(long now)
    {
        if (now < nextGuildInvite || !state.InGuild || !state.HasGuildPermission(GuildRankOptions.CanRecruit) ||
            state.Guild!.MemberCount >= state.Guild.MaxMembers || state.Trading || state.StorageActive) return false;
        foreach (var applicant in guildApplicants.ToArray())
        {
            guildApplicants.Remove(applicant.Key);
            if (applicant.Value.Expires <= now || applicant.Value.Guild != state.Guild.GuildName || state.GuildRanks.SelectMany(rank => rank.Members).Any(member => member.Name.Equals(applicant.Key, StringComparison.OrdinalIgnoreCase))) continue;
            // 只回应玩家明确发来的申请，仍走原邀请、人数及战争校验，未知结果不自动重发。
            nextGuildInvite = now + 5000;
            await connection.Send(new C.EditGuildMember { ChangeType = 0, Name = applicant.Key });
            await report(new("guild", Profile.Id, Reason: "按原权限处理玩家入会申请", Text: applicant.Key));
            return true;
        }
        return false;
    }
}
