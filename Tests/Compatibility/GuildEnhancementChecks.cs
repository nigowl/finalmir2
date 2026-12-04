using System.Drawing;
using System.Reflection;
using Crystal.Native;
using Mir2;
using Server.Helpers;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

internal static class GuildEnhancementChecks
{
    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public int Teleports;
        public override bool CanMove => true;
        public override void Enqueue(Packet packet) => Packets.Add(packet);
        public override void ReceiveChat(string text, ChatType type) => Packets.Add(new S.Chat { Message = text, Type = type });
        public override bool Teleport(Map map, Point point, bool effects = true, byte effectnumber = 0)
        { CurrentMap = map; CurrentLocation = point; Teleports++; return true; }
    }

    public static void Run(Action<bool, string> check)
    {
        Templates(check); Maintenance(check); Names(check); Rally(check); Protocol(check); InstallerConflicts(check);
        var temporary = Path.Combine(Path.GetTempPath(), "mir2-guild-permission-" + Guid.NewGuid());
        Directory.CreateDirectory(temporary);
        try { GuildStorageChecks.Run(check, temporary); }
        finally { Directory.Delete(temporary, true); }
    }

    private static Player Role(int id, string name) => new() { Info = new CharacterInfo { Index = id, Name = name, HP = 100 }, Account = new AccountInfo() };
    private static GuildObject Guild(Player leader)
    {
        var guild = new GuildObject(new GuildInfo(leader, "同袍行会") { GuildIndex = leader.Info.Index });
        leader.MyGuild = guild; leader.MyGuildRank = guild.Ranks[0]; return guild;
    }
    private static void Join(GuildObject guild, Player member, int index = 1)
    {
        while (guild.Ranks.Count <= index) guild.Ranks.Add(new GuildRank { Index = guild.Ranks.Count, Name = "会员" });
        member.MyGuild = guild; member.MyGuildRank = guild.Ranks[index]; member.Info.GuildIndex = guild.Guildindex;
        member.MyGuildRank.Members.Add(new GuildMember { Id = member.Info.Index, Name = member.Name, Player = member, LastLogin = Envir.Main.Now });
        guild.Info.Membercount++;
    }

    private static void Templates(Action<bool, string> check)
    {
        var owner = Role(990100, "模板会长"); var guild = Guild(owner); var member = Role(990101, "普通会员"); Join(guild, member);
        try
        {
            check(GuildRankTemplateRules.IsLegacy(guild), "原两职位未识别");
            foreach (var template in GuildRankTemplates.All)
            {
                GuildRankTemplateRules.Apply(owner, template.Key);
                check(GuildRankTemplateRules.Current(guild) == template.Key && guild.Ranks.SelectMany(rank => rank.Members).Count() == 2, "模板损失成员或权限不完整");
                check(member.MyGuildRank.Index == 4 && member.MyGuildRank.Options == GuildRankOptions.CanStoreItem, "原会员被提升成管理或误获取出权限");
                check(owner.MyGuildRank.Index == 0 && owner.MyGuildRank.Options == (GuildRankOptions)255, "会长权限丢失");
                check(owner.Packets.OfType<S.GuildStatus>().Last().GuildRankName == template.Ranks[0], "在线职位没有同步");
                using var bytes = new MemoryStream(); using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) guild.Info.Save(writer);
                bytes.Position = 0; using var reader = new BinaryReader(bytes); var loaded = new GuildInfo(reader);
                check(loaded.Ranks.Select(rank => rank.Name).SequenceEqual(template.Ranks) && loaded.Ranks[4].Members.Single().Id == member.Info.Index, "职位存档重读改变成员或名称");
            }
            var before = GuildRankTemplateRules.Current(guild);
            GuildRankTemplateRules.Apply(member, "guild"); check(GuildRankTemplateRules.Current(guild) == before, "普通会员可套模板");
            guild.WarringGuilds.Add(guild); GuildRankTemplateRules.Apply(owner, "guild"); check(GuildRankTemplateRules.Current(guild) == before, "战争期间可套模板"); guild.WarringGuilds.Clear();
            guild.Ranks[4].Name = "人工职位"; GuildMaintenanceRules.Maintain(owner, "GUILDAUTOTEMPLATE", "guild");
            check(guild.Ranks[4].Name == "人工职位", "自动维护覆盖人工职位");
        }
        finally { Envir.Main.Guilds.Remove(guild); }
    }

    private static void Maintenance(Action<bool, string> check)
    {
        var owner = Role(990110, "维护会长"); var guild = Guild(owner); var member = Role(990111, "待核会员"); Join(guild, member);
        var entry = member.MyGuildRank.Members.Single(); entry.Player = null;
        var world = Envir.Main; world.CharacterList.Add(member.Info);
        try
        {
            var now = world.Now; member.Info.LastLoginDate = now.AddDays(-31); member.Info.LastLogoutDate = now.AddDays(-31); entry.LastLogin = now.AddDays(-31);
            check(GuildMaintenanceRules.CanRemove(guild, entry), "30天普通离线成员未列入候选");
            entry.LastLogin = now.AddDays(-29); check(!GuildMaintenanceRules.CanRemove(guild, entry), "未到30天/新加入成员被清理"); entry.LastLogin = now.AddDays(-31);
            member.Node = new(member); world.Players.Add(member); check(!GuildMaintenanceRules.CanRemove(guild, entry), "已上线成员被旧计划清理"); world.Players.Remove(member);
            member.MyGuildRank.Options = GuildRankOptions.CanRetrieveItem; check(!GuildMaintenanceRules.CanRemove(guild, entry), "管理权限成员被清理"); member.MyGuildRank.Options = 0;
            member.Info.LastLogoutDate = now; check(!GuildMaintenanceRules.CanRemove(guild, entry), "最近退出成员被清理"); member.Info.LastLogoutDate = now.AddDays(-31);
            guild.WarringGuilds.Add(guild); check(!GuildMaintenanceRules.CanRemove(guild, entry), "战争中仍清理成员"); guild.WarringGuilds.Clear();
            member.Info.GuildIndex++; check(!GuildMaintenanceRules.CanRemove(guild, entry), "不匹配会籍仍清理"); member.Info.GuildIndex--;
            check(GuildMaintenanceRules.CanUpdateNotice(guild), "空公告不可维护");
            guild.Info.Notice = GuildMaintenanceRules.Notice(guild, 2).ToList(); check(GuildMaintenanceRules.CanUpdateNotice(guild), "自动公告不能更新");
            guild.Info.Notice[1] = "人工安排"; var snapshot = guild.Info.Notice.ToArray(); GuildMaintenanceRules.Maintain(owner, "GUILDDAILY", "0");
            check(guild.Info.Notice.SequenceEqual(snapshot), "旧维护计划覆盖人工公告");
            GuildMaintenanceRules.Maintain(member, "GUILDCLEAN", member.Name); check(guild.Info.Membercount == 2, "普通成员能自动清理其他成员");
            var inventory = member.Info.Inventory; var gold = member.Account.Gold;
            GuildMaintenanceRules.Maintain(owner, "GUILDCLEAN", member.Name);
            check(guild.Info.Membercount == 1 && !guild.Ranks.SelectMany(rank => rank.Members).Contains(entry) && member.Info.GuildIndex == -1 &&
                member.Info.Inventory == inventory && member.Account.Gold == gold, "实际清理未同步角色会籍或改变个人资产");
        }
        finally { world.CharacterList.Remove(member.Info); world.Players.Remove(member); world.Guilds.Remove(guild); }
    }

    private static void Names(Action<bool, string> check)
    {
        var state = new GameState(); state.Apply(new S.UserInformation { ObjectID = 1, GuildName = "原行会", Inventory = new UserItem[80], QuestInventory = new UserItem[40], Equipment = new UserItem[14] });
        check(state.Me?.GuildName == "原行会", "登录首包遗漏行会名称");
        state.Apply(new S.ObjectPlayer { ObjectID = 2, GuildName = "另一行会" }); check(state.Actors[2].GuildName == "另一行会", "其他玩家行会名首包遗漏");
        state.Apply(new S.ObjectGuildNameChanged { ObjectID = 2, GuildName = "新行会" }); check(state.Actors[2].GuildName == "新行会", "其他玩家增量未更新");
        state.Apply(new S.GuildStatus { GuildName = "本行会" }); state.Apply(new S.MapChanged()); check(state.Me?.GuildName == "本行会", "切图丢失本人行会名");
        state.Apply(new S.GuildStatus()); check(state.Me?.GuildName == "" && state.User?.GuildName == "", "退会后名称未清除");
    }

    private static void Rally(Action<bool, string> check)
    {
        var map = new Map(new MapInfo { Index = 990120, Title = "集结地图" }) { Width = 12, Height = 12, Cells = new Cell[12, 12] };
        for (var y = 0; y < 12; y++) for (var x = 0; x < 12; x++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        var owner = Role(990120, "集结者"); owner.CurrentMap = map; owner.CurrentLocation = new(5, 5); owner.Node = new(owner); owner.Report = new Reporting(owner);
        var guild = Guild(owner); var member = Role(990121, "应召者"); member.CurrentMap = map; member.CurrentLocation = new(10, 10); member.Node = new(member); Join(guild, member);
        var item = new UserItem(new ItemInfo { Index = 990120, Type = ItemType.Scroll, Shape = GuildRally.Shape, RequiredClass = (RequiredClass)31,
            RequiredGender = RequiredGender.Male | RequiredGender.Female }) { UniqueID = 990120, Count = 50 };
        owner.Info.Inventory[6] = item;
        try
        {
            owner.UseItem(item.UniqueID); check(item.Count == 50, "旧客户端仍消耗穿云箭"); owner.EnableGuildRally();
            owner.UseItem(item.UniqueID); check(item.Count == 50, "无支持成员仍消耗穿云箭"); member.EnableGuildRally();
            S.GuildRallyInvitation Start()
            {
                guild.NextRallyTime = 0; owner.UseItem(item.UniqueID); return member.Packets.OfType<S.GuildRallyInvitation>().Last();
            }
            var invitation = Start(); check(item.Count == 49 && owner.Packets.OfType<S.UseItem>().Last().Success && owner.Packets.OfType<S.ObjectEffect>().Any(p => p.Effect == SpellEffect.GuildRallyFirework), "使用未消耗恰好1支或没有成功回执/烟花");
            owner.UseItem(item.UniqueID); check(item.Count == 49 && !owner.Packets.OfType<S.UseItem>().Last().Success, "行会共用冷却未阻止重复消耗");
            member.RespondGuildRally(new() { Token = Guid.NewGuid(), Accept = true }); check(member.Teleports == 0, "伪造令牌可传送");
            member.RespondGuildRally(new() { Token = invitation.Token, Accept = false }); check(member.Teleports == 0, "拒绝仍传送");
            invitation = Start(); member.RespondGuildRally(new() { Token = invitation.Token, Accept = true });
            check(member.Teleports == 1 && Functions.MaxDistance(owner.CurrentLocation, member.CurrentLocation) == 1, "接受未落在合法相邻格");
            member.RespondGuildRally(new() { Token = invitation.Token, Accept = true }); check(member.Teleports == 1, "同一邀请可重复传送");
            void Denied(Action before, Action after, string message)
            { var p = Start(); var count = member.Teleports; before(); member.RespondGuildRally(new() { Token = p.Token, Accept = true }); check(member.Teleports == count, message); after(); }
            Denied(() => member.Dead = true, () => member.Dead = false, "死亡仍可应召");
            Denied(() => owner.Dead = true, () => owner.Dead = false, "已死亡集结者仍可召人");
            Denied(() => member.TradePartner = owner, () => member.TradePartner = null, "交易中应召绕过资产保护");
            Denied(() => member.MyGuild = null, () => member.MyGuild = guild, "退会后旧邀请仍可用");
            Denied(() => map.Info.NoTeleport = true, () => map.Info.NoTeleport = false, "禁传地图仍应召");
            Denied(() => owner.CurrentMap = new Map(new MapInfo()), () => owner.CurrentMap = map, "集结者切图后邀请仍有效");
            Denied(() => typeof(PlayerObject).GetMethod("ClearGuildRallyJourney", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(owner, null), () => { }, "集结者传送后旧邀请仍有效");
            var time = typeof(Envir).GetProperty(nameof(Envir.Time))!; var now = Envir.Main.Time;
            Denied(() => time.SetValue(Envir.Main, now + GuildRally.Lifetime), () => time.SetValue(Envir.Main, now), "过期邀请仍可用");
            Denied(() => { for (var d = 0; d < 8; d++) { var point = Functions.PointMove(owner.CurrentLocation, (MirDirection)d, 1); map.Cells[point.X, point.Y].Attribute = CellAttribute.HighWall; } },
                () => { for (var y = 0; y < 12; y++) for (var x = 0; x < 12; x++) map.Cells[x, y].Attribute = CellAttribute.Walk; }, "相邻格堵满时传送穿墙或叠格");
            var count = item.Count; guild.NextRallyTime = 0; map.Info.NoRecall = true; owner.UseItem(item.UniqueID);
            check(item.Count == count, "禁止召回仍消耗箭"); map.Info.NoRecall = false;
        }
        finally { Envir.Main.Guilds.Remove(guild); }
    }

    private static void InstallerConflicts(Action<bool, string> check)
    {
        var world = Envir.Main;
        foreach (var item in new[] { new ItemInfo { Name = GuildRally.Name, Type = ItemType.Potion },
            new ItemInfo { Name = "占用的功能编号", Type = ItemType.Scroll, Shape = GuildRally.Shape } })
        {
            world.ItemInfoList.Add(item); var counter = world.ItemIndex; var count = world.ItemInfoList.Count; var rejected = false;
            try { new Server.ConsoleHost.WorldDefinitions(null!, null!).PrepareGuildRally(null!); }
            catch (InvalidDataException) { rejected = true; }
            finally { world.ItemInfoList.Remove(item); }
            check(rejected && world.ItemIndex == counter && world.ItemInfoList.Count == count - 1, "名称或功能编号冲突未在写入前拒绝");
        }
    }

    private static void Protocol(Action<bool, string> check)
    {
        var previous = Packet.IsServer; var token = Guid.NewGuid();
        try
        {
            Packet.IsServer = true;
            check(Packet.ReceivePacket(new C.GuildRallyRequest().GetPacketBytes().ToArray(), out _) is C.GuildRallyRequest, "能力包工厂遗漏");
            var answer = (C.GuildRallyResponse)Packet.ReceivePacket(new C.GuildRallyResponse { Token = token, Accept = true }.GetPacketBytes().ToArray(), out _);
            check(answer.Token == token && answer.Accept, "确认令牌序列化改变"); Packet.IsServer = false;
            var invitation = (S.GuildRallyInvitation)Packet.ReceivePacket(new S.GuildRallyInvitation { Token = token, Caller = "集结者", Guild = "同袍行会", MapTitle = "盟重", MapIndex = 3, RemainingMilliseconds = 30000 }.GetPacketBytes().ToArray(), out _);
            check(invitation.Token == token && invitation.Guild == "同袍行会" && invitation.MapIndex == 3 && invitation.RemainingMilliseconds == 30000, "集结邀请原TCP往返丢字段");
            check((int)ServerPacketIds.GuildRallyInvitation > (int)ServerPacketIds.QuestTeleportResult && (int)ClientPacketIds.GuildRallyRequest > (int)ClientPacketIds.QuestTeleportRequest, "包编号未末尾追加");
        }
        finally { Packet.IsServer = previous; }
    }
}
