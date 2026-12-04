using Godot;
using C = ClientPackets;
using S = ServerPackets;

public partial class Main
{
    private ConfirmationDialog guildRallyDialog = null!;
    private S.GuildRallyInvitation? guildRallyInvitation;
    private long guildRallyExpires;

    private void BuildGuildRally()
    {
        guildRallyDialog = new ConfirmationDialog { Name = "GuildRallyConfirmation", Title = "穿云箭 · 行会集结" };
        game.AddChild(guildRallyDialog);
        guildRallyDialog.GetOkButton().Text = "前往集结"; guildRallyDialog.GetCancelButton().Text = "暂不前往";
        guildRallyDialog.Confirmed += () => RespondGuildRally(true);
        guildRallyDialog.Canceled += () => RespondGuildRally(false);
    }

    private void GuildRallyPacket(Packet packet)
    {
        if (packet is S.UserInformation and not S.HeroInformation && Assets.SupportsGuildRally) Send(new C.GuildRallyRequest());
        if (packet is S.GuildRallyInvitation invite)
        {
            if (guildRallyInvitation != null) RespondGuildRally(false);
            guildRallyInvitation = invite;
            guildRallyExpires = Environment.TickCount64 + Math.Clamp(invite.RemainingMilliseconds, 0, GuildRally.Lifetime);
            if (State.Me?.Dead != false || !State.InGuild || invite.Guild != State.Guild?.GuildName) { RespondGuildRally(false); return; }
            guildRallyDialog.DialogText = $"{invite.Caller} 在「{invite.MapTitle}」施放了穿云箭。\n是否传送到对方身旁？\n邀请30秒内有效；请留意目标区域的战斗风险。";
            guildRallyDialog.PopupCentered(new Vector2I(360, 160));
        }
        if (packet is S.MapInformation or S.MapChanged or S.Death or S.Disconnect or S.LogOutSuccess or S.ReturnToLogin ||
            packet is S.GuildStatus status && status.GuildName != guildRallyInvitation?.Guild)
            ClearGuildRally();
    }

    private void ProcessGuildRally()
    {
        if (guildRallyInvitation != null && Environment.TickCount64 >= guildRallyExpires) RespondGuildRally(false);
    }

    private void RespondGuildRally(bool accept)
    {
        var invite = guildRallyInvitation;
        if (invite == null) return;
        if (accept && (Environment.TickCount64 >= guildRallyExpires || State.Me?.Dead != false || State.Trading || InventoryTransferPending || AppraisalBusy() || automation.PendingItem != 0))
        { Log("当前有未完成操作或邀请已过期，请稍后再集结。", ChatType.Hint); accept = false; }
        ClearGuildRally();
        if (HandshakeReady) Send(new C.GuildRallyResponse { Token = invite.Token, Accept = accept });
    }

    private void ClearGuildRally() { guildRallyInvitation = null; guildRallyExpires = 0; guildRallyDialog?.Hide(); }
}
