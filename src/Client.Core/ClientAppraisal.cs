using C = ClientPackets;

namespace Crystal.Native;

public static class ClientAppraisal
{
    // 鉴定串行保护物品，不能把原服移动和战斗一起锁住；未知回执仍不放行资产请求。
    public static bool Blocks(Packet pending, Packet packet) => !ReferenceEquals(packet, pending) &&
        packet is not (C.KeepAlive or C.LogOut or C.Chat or C.ClientVersion or C.Login or C.StartGame or
            C.Turn or C.Walk or C.Run or C.Attack or C.RangeAttack or C.Magic or C.ChangeAMode or C.ChangePMode or
            C.RequestGuildInfo or C.RefreshFriends or C.ReadMail);
}
