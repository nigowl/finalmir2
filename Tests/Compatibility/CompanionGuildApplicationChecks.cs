using System.Collections;
using System.Reflection;
using Crystal.Native;
using Mir2.Companion;
using Mir2.Companions;
using S = ServerPackets;

internal static class CompanionGuildApplicationChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        var profile = new CompanionProfile { Id = Guid.NewGuid(), Name = "申请验证", Chat = false, LlmMode = 0 };
        var session = new CompanionSession(new(profile, "test", "private", true, "127.0.0.1", 1, "test", "test", CompanionProtocol.Fingerprint, "", "", "", 1), _ => Task.CompletedTask);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(CompanionSession);
        var state = (GameState)type.GetField("state", flags)!.GetValue(session)!;
        var queue = (IDictionary)type.GetField("guildApplicants", flags)!.GetValue(session)!;
        bool Receive(string sender, string text) => (bool)type.GetMethod("ReceiveGuildApplication", flags)!.Invoke(session, [sender, text])!;
        void Guild(string name, GuildRankOptions permission) => state.Apply(new S.GuildStatus { GuildName = name, MyOptions = permission, MaxMembers = 5 });
        try
        {
            Guild("原行会", GuildRankOptions.CanRecruit);
            var application = Mir2.GuildRecruitment.Application("原行会");
            check(!Receive("申请者", "他说：" + application) && queue.Count == 0, "引述申请误触发邀请");
            check(!Receive("申请者", Mir2.GuildRecruitment.Application("别的行会")) && queue.Count == 0, "其他行会的申请进入队列");
            check(Receive("申请者", application) && queue.Count == 1, "关闭聊天/LLM时未处理明确申请");
            Receive("申请者", application); check(queue.Count == 1, "重复申请重复排队");
            Guild("新行会", GuildRankOptions.CanRecruit);
            var invited = await (Task<bool>)type.GetMethod("InviteGuildApplicant", flags)!.Invoke(session, [Environment.TickCount64])!;
            check(!invited && queue.Count == 0, "换会后把旧申请邀请进新行会");
            Guild("原行会", 0); Receive("申请者", application); check(queue.Count == 0, "无招募权限仍排邀请");
            Guild("原行会", GuildRankOptions.CanRecruit);
            for (var i = 0; i < 30; i++) Receive("申请者" + i, application);
            check(queue.Count == 16, "申请队列没有上限");
        }
        finally { await session.Stop(); }
    }
}
