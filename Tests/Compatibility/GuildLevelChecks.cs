using Server;
using Server.Helpers;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

internal static class GuildLevelChecks
{
    public static void Run(Action<bool, string> check)
    {
        int[] capacities = [5, 10, 20, 40, 80, 160, 320, 640, 1280];
        for (var level = 1; level <= 9; level++) check(GuildLevelRules.Capacity(level) == capacities[level - 1], "行会人数未逐级翻倍：" + level);
        var world = Envir.Main; var experience = Settings.Guild_ExperienceList; var rate = Settings.Guild_ExpRate;
        var player = new PlayerObject { Info = new CharacterInfo { Name = "等级会长", Index = 990017 } };
        var info = new GuildInfo(player, "等级检查") { GuildIndex = 990017 };
        var guild = new GuildObject(info);
        try
        {
            check(info.Level == 1 && info.MemberCap == 5, "新建行会不是1级5人");
            info.Membercount = 5; check(!guild.HasRoom(), "1级满员仍可招收"); info.Membercount = 1;
            foreach (var old in new byte[] { 0, 16, 255 })
            {
                info.Level = old;
                using var memory = new MemoryStream(); using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true)) info.Save(writer);
                memory.Position = 0; using var reader = new BinaryReader(memory); var loaded = new GuildInfo(reader);
                check(loaded.Level == (old == 0 ? 1 : 9) && loaded.MemberCap == (old == 0 ? 5 : 1280) &&
                    loaded.Ranks[0].Members.Single().Id == player.Info.Index && memory.Position == memory.Length,
                    "旧等级未按原存档布局收敛到1–9，或改动成员：" + old);
            }
            Settings.Guild_ExperienceList = Enumerable.Repeat(100L, 10).ToList(); Settings.Guild_ExpRate = 1;
            info.Level = 1; info.Experience = 0; info.RefreshProgression();
            guild.GainExp(100); check(info.Level == 2 && info.Experience == 0 && info.MemberCap == 10, "恰好达到升级经验未升级或重复保留已用经验");
            guild.GainExp(250); check(info.Level == 4 && info.Experience == 50 && info.MemberCap == 40, "连续升级未保留正确余量");
            guild.GainExp(uint.MaxValue); check(info.Level == 9 && info.MemberCap == 1280 && info.MaxExperience == 0, "行会升级超过9级或最高容量错误");
            var max = info.Experience; guild.GainExp(uint.MaxValue); check(info.Experience == max, "满级行会仍无界累加升级经验");
            info.Membercount = 1279; check(guild.HasRoom(), "9级未满提前拒绝"); info.Membercount = 1280; check(!guild.HasRoom(), "9级超过1280人");
            var text = Mir2.GuildRecruitment.Application(info.Name);
            check(Mir2.GuildRecruitment.IsApplication(text, info.Name) && !Mir2.GuildRecruitment.IsApplication(text, "别的行会") &&
                !Mir2.GuildRecruitment.IsApplication("他说：" + text, info.Name), "行会申请未限定本人明确申请及目标行会");
        }
        finally { world.Guilds.Remove(guild); Settings.Guild_ExperienceList = experience; Settings.Guild_ExpRate = rate; }
    }
}
