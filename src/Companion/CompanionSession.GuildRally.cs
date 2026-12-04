using C = ClientPackets;
using S = ServerPackets;

namespace Mir2.Companion;

public sealed partial class CompanionSession
{
    private async Task GuildRallyPacket(Packet packet)
    {
        if (packet is not S.GuildRallyInvitation invite) return;
        var user = state.User;
        var accept = user != null && !Paused && Profile.Guilds.Mode != "off" && Profile.Guilds.Siege && Knowledge is { AllowPk: true, Guild.Action: "siege" } &&
            Knowledge.Goal?.MapId == invite.MapIndex && invite.Guild == state.Guild?.GuildName && state.Me?.Dead == false &&
            user.HP * 100L > Math.Max(1, state.CalculateStats()[Stat.HP]) * 65 && !state.Trading && !state.StorageActive && pendingNpc == 0 &&
            pendingAsset == null && !publicPurchases.Pending && !protection.Paused && protection.PendingItem == 0 && repairItem == 0 && preparedSkill == null && pendingSkill == Spell.None;
        await connection.Send(new C.GuildRallyResponse { Token = invite.Token, Accept = accept });
        await report(new("guild", Profile.Id, accept ? "响应穿云箭" : "暂不集结", "集结者：" + invite.Caller + "；目标：" + invite.MapTitle));
    }
}
