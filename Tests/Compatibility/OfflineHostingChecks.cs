using Crystal.Native;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;
using C = ClientPackets;
using S = ServerPackets;

internal static class OfflineHostingChecks
{
    public static void Run(Action<bool,string> check)
    {
        check(OfflineHostingRules.HasSlot(3,2,5,4)&&!OfflineHostingRules.HasSlot(3,3,5,2)&&
            !OfflineHostingRules.HasSlot(3,2,5,5)&&!OfflineHostingRules.HasSlot(0,0,5,0),
            "托管人数或共享陪玩并发名额上限未强制执行");
        var logout=DateTimeOffset.UtcNow;var deadline=OfflineHostingRules.Deadline(logout,logout.AddDays(1),24);
        check(deadline==logout.AddHours(12)&&OfflineHostingRules.Deadline(logout,logout.AddHours(2),12)==logout.AddHours(2),
            "托管截止时间未限制最多12小时或没有尊重较早的存档到期时间");
        Packet.IsServer=true;
        var request=(C.OfflineHostingRequest)Packet.ReceivePacket(new C.OfflineHostingRequest{Enabled=true}.GetPacketBytes().ToArray(),out var extra)!;
        check(request.Enabled&&extra.Length==0,"托管开关没有通过原TCP包往返");
        var token=OfflineHostingRegistry.ExpectLogin(876543);
        check(!OfflineHostingRegistry.ClaimLogin(876543,new string('0',64))&&OfflineHostingRegistry.ClaimLogin(876543,token)&&
            !OfflineHostingRegistry.ClaimLogin(876543,token),"托管登录许可未校验令牌或未限制为一次使用");
        var claim=(C.OfflineHostingClaim)Packet.ReceivePacket(new C.OfflineHostingClaim{Account="account",Token=token}.GetPacketBytes().ToArray(),out extra)!;
        check(claim.Account=="account"&&claim.Token==token&&extra.Length==0,"托管登录许可包无法往返");
        Packet.IsServer=false;
        var status=(S.OfflineHostingStatus)Packet.ReceivePacket(new S.OfflineHostingStatus{Enabled=true,CanEnable=true,MaxHours=11,MaxOnline=3}.GetPacketBytes().ToArray(),out extra)!;
        var state=new GameState();state.Apply(status);
        check(state.OfflineHostingEnabled&&status.CanEnable&&status.MaxHours==11&&status.MaxOnline==3&&extra.Length==0,"客户端没有应用服务端托管状态及管理员上限");
        status=(S.OfflineHostingStatus)Packet.ReceivePacket(new S.OfflineHostingStatus{Enabled=false,CanEnable=false,MaxOnline=0,Reason="服务器当前已关闭离线托管。"}.GetPacketBytes().ToArray(),out extra)!;
        check(!status.CanEnable&&status.Reason.Contains("关闭")&&extra.Length==0,"托管不可用原因/开关状态未通过协议返回");

        var account=new AccountInfo{Index=876543,AccountID="hosting",Password="Pass123"};
        var character=new CharacterInfo{Index=876544,Name="Hosting",AccountInfo=account};
        OfflineHostingRegistry.Set(account,character,"Pass123");
        check(OfflineHostingRegistry.TryGet(character.Index,out var saved)&&
            saved.AccountId==account.Index&&saved.CharacterId==character.Index&&saved.Password=="Pass123","托管凭据没有绑定已验证账户/角色");
        OfflineHostingRegistry.Remove(character.Index);
        check(!OfflineHostingRegistry.TryGet(character.Index,out _),"关闭托管后仍保留进程内凭据");
    }
}
