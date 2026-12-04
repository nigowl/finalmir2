namespace Server.MirObjects;

public partial class PlayerObject
{
    public bool GuildLevelPresentationEnabled { get; private set; }
    private (int Guild, byte Level) guildLevelPresentation;
    public void EnableGuildLevelPresentation()
    {
        if (GuildLevelPresentationEnabled || CurrentMap == null) return;
        GuildLevelPresentationEnabled = true;
        foreach (var player in CurrentMap.Players) player.SendGuildLevel(this);
    }
    public void SendGuildLevel(HumanObject recipient)
    {
        if (recipient is not PlayerObject { GuildLevelPresentationEnabled: true } viewer || CurrentMap == null || CurrentMap != viewer.CurrentMap ||
            !Functions.InRange(CurrentLocation, viewer.CurrentLocation, Globals.DataRange) || Hidden && viewer != this) return;
        viewer.Enqueue(new ServerPackets.ObjectGuildLevel { ObjectID = ObjectID, Level = MyGuild?.Info.Level ?? 0 });
    }
    public void RefreshGuildLevelPresentation()
    {
        var current = (MyGuild?.Guildindex ?? 0, MyGuild?.Info.Level ?? (byte)0);
        if (current == guildLevelPresentation) return;
        guildLevelPresentation = current;
        if (CurrentMap != null) foreach (var viewer in CurrentMap.Players) SendGuildLevel(viewer);
    }
}
