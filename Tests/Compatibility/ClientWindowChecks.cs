using System.Buffers.Binary;
using Crystal.Native;
using Client.MirObjects;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;

internal static class ClientWindowChecks
{
    public static void Run(Action<bool, string> check)
    {
        var pending = new C.AppraiseEquipment { ScrollID = 4, ItemID = 5 };
        check(!ClientAppraisal.Blocks(pending, pending), "鉴定本次原请求被自身拦截");
        Packet[] allowed = [new C.KeepAlive(), new C.Chat(), new C.LogOut(), new C.Turn(), new C.Walk(), new C.Run(),
            new C.Attack(), new C.RangeAttack(), new C.Magic(), new C.ChangeAMode(), new C.ChangePMode(), new C.RequestGuildInfo(), new C.RefreshFriends(), new C.ReadMail()];
        foreach (var packet in allowed) check(!ClientAppraisal.Blocks(pending, packet), "鉴定阻塞非资产动作：" + packet.GetType().Name);
        Packet[] blocked = [new C.AppraiseEquipment(), new C.UseItem(), new C.MoveItem(), new C.MergeItem(), new C.SplitItem(), new C.EquipItem(),
            new C.RemoveItem(), new C.DropItem(), new C.DropGold(), new C.StoreItem(), new C.TakeBackItem(), new C.BuyItem(), new C.SellItem(),
            new C.RepairItem(), new C.PickUp(), new C.RecycleItem(), new C.CallNPC(), new C.DepositTradeItem(), new C.TransferHeroItem(), new C.StorageRequest()];
        foreach (var packet in blocked) check(ClientAppraisal.Blocks(pending, packet), "鉴定未知期间放行资产请求：" + packet.GetType().Name);
        VerifyCursors(check); VerifyDirectory(check);
    }

    private static void VerifyCursors(Action<bool, string> check)
    {
        var bytes = new byte[86];
        void U16(int at, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at, 2), value);
        void I32(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at, 4), value);
        U16(2, 2); U16(4, 1); bytes[6] = bytes[7] = 2; U16(10, 1); U16(12, 1); I32(14, 64); I32(18, 22);
        I32(22, 40); I32(26, 2); I32(30, 4); U16(34, 1); U16(36, 32);
        bytes[62] = 10; bytes[63] = 20; bytes[64] = 30; bytes[65] = 255;
        bytes[70] = 40; bytes[71] = 50; bytes[72] = 60; bytes[73] = 128; bytes[82] = 0x40;
        var image = CursorReader.Read(bytes);
        check(image is { Width: 2, Height: 2, HotspotX: 1, HotspotY: 1 }, "原光标尺寸或点击热点丢失");
        check(image.Pixels[0] == 60 && image.Pixels[1] == 50 && image.Pixels[2] == 40 && image.Pixels[3] == 128, "光标倒序BGRA或半透明解码错误");
        check(image.Pixels[7] == 0 && image.Pixels[8] == 30 && image.Pixels[11] == 255, "光标AND掩码或行次序错误");
        foreach (var invalid in new[] { bytes[..20], bytes[..80], Change(2, 1), Change(6, 200), Change(10, 2), Change(18, 255), Change(36, 8) })
        {
            var rejected = false;
            try { CursorReader.Read(invalid); } catch (InvalidDataException) { rejected = true; }
            check(rejected, "未知或越界光标没有明确拒绝");
        }
        byte[] Change(int at, byte value) { var copy = bytes.ToArray(); copy[at] = value; return copy; }
    }

    private static void VerifyDirectory(Action<bool, string> check)
    {
        var world = Envir.Main; var saved = world.Guilds.ToArray(); world.Guilds.Clear();
        try
        {
            var empty = PublicGuildDirectory.Read(-10);
            check(empty.Total == 0 && empty.Items.Length == 0 && empty.Page == 0, "空行会目录或负页码错误");
            for (var index = 0; index < 11; index++)
                _ = new GuildObject(new GuildInfo(new PlayerObject { Info = new CharacterInfo { Index = index + 1, Name = "测试会长" } }, $"测试行会{index:00}") { GuildIndex = index + 1 });
            var first = PublicGuildDirectory.Read(0); var last = PublicGuildDirectory.Read(int.MaxValue);
            check(first.Total == 11 && first.Items.Length == 8 && last.Items.Length == 3 && last.Page == 1, "行会目录没有完整分页或收缩尾页");
            check(first.Items.All(i => i.Leader == "测试会长" && i.Recruiter.Length == 0), "离线成员被当成在线招募者");
            check(first.RequiredLevel == Server.Settings.Guild_RequiredLevel && first.CreationCosts.Length == Server.Settings.Guild_CreationCostList.Count, "建会指引没有采用实际版本条件");
            check(first.Items.Select(i => i.Id).Intersect(last.Items.Select(i => i.Id)).Count() == 0, "行会目录跨页重复");
        }
        finally { world.Guilds.Clear(); world.Guilds.AddRange(saved); }
    }
}
