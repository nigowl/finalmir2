using Server.MirObjects;

namespace Server.Helpers;

public static class GuildRankTemplateRules
{
    public static bool IsLegacy(GuildObject guild) => guild.Ranks.Count is >= 1 and <= 2 && guild.Ranks[0].Index == 0 &&
        guild.Ranks[0].Options == (GuildRankOptions)255 && guild.Ranks[0].Name is "会长" or "Leader" or "Guild Leader" &&
        (guild.Ranks.Count == 1 || guild.Ranks[1].Index == 1 && guild.Ranks[1].Options == 0 && guild.Ranks[1].Name is "会员" or "Members" or "Member");
    public static string Current(GuildObject guild) => Mir2.GuildRankTemplates.All.FirstOrDefault(template => guild.Ranks.Count == template.Ranks.Length &&
        guild.Ranks.Select((rank, i) => rank.Index == i && rank.Name == template.Ranks[i] && rank.Options == Mir2.GuildRankTemplates.Permissions(i)).All(match => match))?.Key ?? "";

    public static string Apply(PlayerObject owner, string key)
    {
        var template = Mir2.GuildRankTemplates.Find(key);
        if (template == null) return "未知的职位模板。";
        var guild = owner.MyGuild;
        if (guild == null || owner.MyGuildRank?.Index != 0 || !owner.MyGuildRank.Members.Any(member => member.Id == owner.Info.Index)) return "只有当前行会会长可以应用职位模板。";
        if (guild.IsAtWar()) return "战争期间暂不能应用职位模板。";
        var members = guild.Ranks.SelectMany(rank => rank.Members.Select(member => (Member: member, Rank: rank))).ToArray();
        if (members.Select(entry => entry.Member.Id).Distinct().Count() != members.Length || members.Count(entry => entry.Rank.Index == 0) != 1)
            return "行会成员或会长资料异常，未修改职位。";
        var ranks = template.Ranks.Select((name, index) => new GuildRank { Name = name, Index = index, Options = Mir2.GuildRankTemplates.Permissions(index) }).ToList();
        foreach (var (member, old) in members)
        {
            var rank = old.Index == 0 ? 0 : old.Options.HasFlag(GuildRankOptions.CanChangeRank) ? 1 :
                (old.Options & (GuildRankOptions.CanKick | GuildRankOptions.CanChangeNotice)) != 0 ? 2 : old.Options.HasFlag(GuildRankOptions.CanRetrieveItem) ? 3 : 4;
            ranks[rank].Members.Add(member);
            if (member.Player is PlayerObject player && player.MyGuild == guild) player.MyGuildRank = ranks[rank];
        }
        guild.Ranks = ranks; guild.Info.Membercount = members.Length; guild.NeedSave = true;
        foreach (var player in guild.GetOnlinePlayers())
        { player.GuildMembersChanged = true; guild.SendGuildStatus(player); player.Enqueue(new ServerPackets.GuildMemberChange { Status = 255, Ranks = ranks }); }
        return $"已应用{template.Name}职位模板；{template.Ranks[4]}可存入仓库，{template.Ranks[3]}及以上可取出。";
    }
}
