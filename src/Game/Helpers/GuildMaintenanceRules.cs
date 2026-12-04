using System.Globalization;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.Helpers;

public static class GuildMaintenanceRules
{
    private const string Warehouse = "仓库：普通成员可存入，授权成员可取出；资金由会长管理。";
    private const string Activity = "活跃：离线满30天的普通成员会被清理，管理职位保留。";
    private static readonly string[] Sieges = ["攻城：按已报名战期集结，留意会聊。", "攻城：等待开启攻城权限。", "攻城：暂未安排。"];

    public static string[] Notice(GuildObject guild, int siege) => ["[行会日常] " + guild.Name, Warehouse, Activity,
        Sieges[Math.Clamp(siege, 0, 2)], "维护日期：" + Envir.Main.Now.AddHours(8).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)];

    public static bool CanUpdateNotice(GuildObject guild) => guild.Info.Notice.Count == 0 ||
        guild.Info.Notice.Count == 5 && guild.Info.Notice[0] == "[行会日常] " + guild.Name && guild.Info.Notice[1] == Warehouse &&
        guild.Info.Notice[2] == Activity && Sieges.Contains(guild.Info.Notice[3]) && guild.Info.Notice[4].StartsWith("维护日期：", StringComparison.Ordinal) &&
        DateOnly.TryParseExact(guild.Info.Notice[4][5..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    public static bool CanRemove(GuildObject guild, GuildMember member)
    {
        if (guild.IsAtWar() || Envir.Main.Players.Any(player => player.Node != null && player.Info.Index == member.Id)) return false;
        var rank = guild.Ranks.FirstOrDefault(rank => rank.Members.Contains(member));
        if (rank == null || rank.Index == 0 || (rank.Options & ~GuildRankOptions.CanStoreItem) != 0) return false;
        var role = Envir.Main.CharacterList.FirstOrDefault(role => role.Index == member.Id);
        if (role == null || role.GuildIndex != guild.Guildindex || role.Name != member.Name) return false;
        var last = new[] { member.LastLogin, role.LastLoginDate, role.LastLogoutDate }.Max();
        return last > DateTime.MinValue && last <= Envir.Main.Now.AddDays(-30);
    }

    public static string Maintain(PlayerObject owner, string command, string value)
    {
        var guild = owner.MyGuild;
        if (guild == null || owner.MyGuildRank?.Index != 0 || !owner.MyGuildRank.Members.Any(member => member.Id == owner.Info.Index)) return "只有当前行会会长可以维护行会。";
        if (command == "GUILDAUTOTEMPLATE")
            return GuildRankTemplateRules.IsLegacy(guild) || GuildRankTemplateRules.Current(guild).Length > 0 ? GuildRankTemplateRules.Apply(owner, value) : "已保留自定义职位。";
        if (command == "GUILDDAILY")
        {
            if (!owner.MyGuildRank.Options.HasFlag(GuildRankOptions.CanChangeNotice)) return "当前职位没有修改公告权限。";
            if (!CanUpdateNotice(guild)) return "已保留人工编写的行会公告。";
            if (!int.TryParse(value, out var siege) || siege is < 0 or > 2) return "无效的行会活动安排。";
            owner.EditGuildNotice(Notice(guild, siege).ToList()); return "已更新行会日常公告。";
        }
        if (!owner.MyGuildRank.Options.HasFlag(GuildRankOptions.CanKick)) return "当前职位没有移除成员权限。";
        var member = guild.Ranks.SelectMany(rank => rank.Members).FirstOrDefault(member => member.Name == value);
        if (member == null || !CanRemove(guild, member)) return "该成员不符合离线满30天的普通成员清理条件。";
        return guild.DeleteMember(owner, member.Name) ? "已清理长期离线成员。" : "当前不能清理该成员。";
    }
}
