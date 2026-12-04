using System.Drawing;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects;

public partial class PlayerObject
{
    private sealed record RallyInvitation(Guid Token, PlayerObject Caller, GuildObject Guild, Map Destination, Map Origin, long Expires, long CallerJourney);
    private RallyInvitation pendingGuildRally;
    private bool guildRallyEnabled;
    private long guildRallyJourney;
    public void EnableGuildRally() => guildRallyEnabled = true;

    private bool RallyReady() => Node != null && !Dead && CanMove && !Fishing && TradePartner == null && ItemRentalPartner == null &&
        CurrentMap != null && !CurrentMap.Info.NoTeleport && !CurrentMap.Info.NoEscape && !CurrentMap.Info.GT;

    private bool StartGuildRally(UserItem item, Action<string> rejection = null)
    {
        string error = null;
        if (!guildRallyEnabled) error = "当前客户端不支持行会集结，请更新客户端。";
        else if (MyGuild == null || MyGuildRank == null || !MyGuildRank.Members.Any(member => member.Id == Info.Index)) error = "加入行会后才能使用穿云箭。";
        else if (!RallyReady() || CurrentMap.Info.NoRecall) error = "当前状态或地图禁止行会集结。";
        else if (item.RentalInformation != null || item.SealedInfo != null || item.ExpireInfo?.ExpiryDate <= Envir.Now || item.SoulBoundId >= 0 && item.SoulBoundId != Info.Index) error = "这支穿云箭当前不能使用。";
        else if (Envir.Time < MyGuild.NextRallyTime) error = $"本会穿云箭仍需冷却{(MyGuild.NextRallyTime - Envir.Time + 999) / 1000}秒。";
        if (error != null) { if (rejection != null) rejection(error); else ReceiveChat(error, ChatType.System); return false; }
        var recipients = MyGuild.GetOnlinePlayers().Where(player => player != this && player.Node != null && player.guildRallyEnabled).ToArray();
        if (recipients.Length == 0)
        { const string reason = "当前没有支持集结的其他在线行会成员，未消耗穿云箭。"; if (rejection != null) rejection(reason); else ReceiveChat(reason, ChatType.System); return false; }
        MyGuild.NextRallyTime = Envir.Time + GuildRally.Cooldown;
        var token = Guid.NewGuid();
        foreach (var player in recipients)
        {
            player.pendingGuildRally = new(token, this, MyGuild, CurrentMap, player.CurrentMap, Envir.Time + GuildRally.Lifetime, guildRallyJourney);
            player.Enqueue(new S.GuildRallyInvitation { Token = token, Caller = Name, Guild = MyGuild.Name + (MyGuild.Conquest == null ? "" : "[" + MyGuild.Conquest.Info.Name + "]"),
                MapTitle = CurrentMap.Info.Title, MapIndex = CurrentMap.Info.Index, RemainingMilliseconds = GuildRally.Lifetime });
        }
        var firework = new S.ObjectEffect { ObjectID = ObjectID, Effect = SpellEffect.GuildRallyFirework };
        Enqueue(firework); Broadcast(firework);
        ReceiveChat($"穿云箭已升空，已向{recipients.Length}名行会成员发出集结邀请，有效期30秒。", ChatType.System);
        return true;
    }

    public void RespondGuildRally(ClientPackets.GuildRallyResponse response)
    {
        var invite = pendingGuildRally;
        if (invite == null || invite.Token != response.Token) { if (response.Accept) ReceiveChat("集结邀请已失效。", ChatType.System); return; }
        // 先消费邀请，再校验当前资格；重复确认和迟到回包不能再次传送。
        pendingGuildRally = null;
        if (!response.Accept) return;
        var caller = invite.Caller;
        if (Envir.Time >= invite.Expires || MyGuild != invite.Guild || caller.MyGuild != invite.Guild ||
            MyGuildRank?.Members.Any(member => member.Id == Info.Index) != true || caller.MyGuildRank?.Members.Any(member => member.Id == caller.Info.Index) != true ||
            !RallyReady() || !caller.RallyReady() || CurrentMap != invite.Origin || caller.CurrentMap != invite.Destination || caller.guildRallyJourney != invite.CallerJourney || caller.CurrentMap.Info.NoRecall)
        { ReceiveChat("集结已过期，或双方状态、地图、会籍发生变化，未传送。", ChatType.System); return; }
        Point? landing = null;
        for (var direction = 0; direction < 8; direction++)
        {
            var point = Functions.PointMove(caller.CurrentLocation, (MirDirection)direction, 1);
            var map = caller.CurrentMap;
            if (!map.ValidPoint(point) || map.DoorIndex != null && !map.CheckDoorOpen(point) || map.GetCell(point).Objects?.Any(obj => obj.Blocking) == true ||
                map.Info.Movements.Any(exit => exit.Source == point)) continue;
            landing = point; break;
        }
        if (landing == null) { ReceiveChat("集结者身旁没有可用落点，本次未传送。", ChatType.System); return; }
        if (!Teleport(caller.CurrentMap, landing.Value)) { ReceiveChat("当前不满足地图进入条件，集结传送失败。", ChatType.System); return; }
        NPCSpeech.Clear(); NPCSuccess.Clear(); NPCPage = null; NPCObjectID = 0; NPCScriptID = 0;
        foreach (var action in ActionList.Where(action => action.Type == DelayedType.NPC)) action.FlaggedToRemove = true;
        Enqueue(new S.NPCResponse { Page = [] });
        ReceiveChat("已响应穿云箭，抵达" + caller.Name + "身旁。", ChatType.System);
    }

    private void ClearGuildRallyJourney() { pendingGuildRally = null; guildRallyJourney++; }
}
