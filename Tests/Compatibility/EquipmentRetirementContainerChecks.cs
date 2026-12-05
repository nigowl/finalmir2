using System.Text;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

internal static class EquipmentRetirementContainerChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var world = Envir.Main; var previous = DatabaseStorage.Current; var store = new Memory(); DatabaseStorage.Current = store;
        ulong unique = 8000000;
        UserItem Item(bool retired) => new(world.GetItemInfo(retired ? 39 : 1)) { UniqueID = ++unique, CurrentDura = 7000, MaxDura = 9000, AddedStats = new() { [Stat.MaxDC] = 7 } };
        byte[] Encode(Action<BinaryWriter> save) { using var data = new MemoryStream(); using (var writer = new BinaryWriter(data, Encoding.UTF8, true)) save(writer); return data.ToArray(); }
        BinaryReader Read(string name) => new(store.Read(name));
        var role = new CharacterInfo { Index = 9898, Name = "淘汰夹具", CreationIP = "", HP = 123, MP = 456, TradeGold = 78, LastLogoutDate = DateTime.UtcNow, Heroes = new HeroInfo[1] };
        var account = new AccountInfo { Index = 9898, AccountID = "retirement-check", Gold = 7654321, Credit = 45 }; account.Characters.Add(role); role.AccountInfo = account;
        var hero = new HeroInfo(new ClientPackets.NewHero { Name = "淘汰英雄" }) { Index = 9898, HP = 567, MP = 678 };
        var parent = Item(false); parent.Slots = [Item(true), Item(false)]; role.Inventory[0] = parent; role.Inventory[1] = Item(true);
        role.Equipment[0] = Item(true); role.QuestInventory[0] = Item(true); role.Trade[0] = Item(true); role.CurrentRefine = Item(true);
        hero.Equipment[0] = Item(true); account.Storage[0] = Item(true); account.Storage[1] = Item(false);
        var mail = new MailInfo(role.Index) { Sender = "夹具", Message = "保留金币和其他附件", Gold = 34567, DateSent = DateTime.UtcNow };
        mail.Items.Add(Item(true)); mail.Items.Add(Item(false)); role.Mail.Add(mail);
        var auction = new AuctionInfo(role, Item(true), 100, MarketItemType.Consign);
        void Accounts() => store.Write(Envir.AccountPath, Encode(writer =>
        {
            writer.Write(Envir.Version); writer.Write(Envir.CustomVersion); writer.Write(9999); writer.Write(9999); writer.Write(unique); writer.Write(9999);
            writer.Write(1); writer.Write(9999); writer.Write(1); hero.Save(writer); writer.Write(1); account.Save(writer);
            writer.Write(9999UL); writer.Write(1); auction.Save(writer); writer.Write(9999UL); writer.Write(0); writer.Write(0);
        }));
        var guild = new GuildInfo(new PlayerObject { Info = role }, "淘汰行会") { GuildIndex = 9898, Gold = 987654, Level = 4 };
        guild.StoredItems[0] = new() { Item = Item(true), UserId = 123456789 }; guild.StoredItems[1] = new() { Item = Item(false), UserId = 987654321 };
        var guildPath = Path.Combine(Settings.GuildPath, "9898.mgd"); store.Write(guildPath, Encode(guild.Save));
        var archivePath = Path.Combine(Envir.ArchivePath, "fixture.MirCA");
        store.Write(archivePath, Encode(writer => { writer.Write(Envir.Version); writer.Write(Envir.CustomVersion); role.Save(writer); }));
        var goodsPath = Path.Combine(Settings.GoodsPath, "fixture.msd"); var goods = new[] { Item(true), Item(false) };
        store.Write(goodsPath, Encode(writer => { writer.Write(9999); writer.Write(Envir.Version); writer.Write(Envir.CustomVersion); writer.Write(2); foreach (var item in goods) item.Save(writer); }));
        try
        {
            Accounts(); var result = EquipmentRetirementAssets.Prepare(store, [39]);
            check(result.Items == 19 && result.Snapshots.Count == 4, "容器清理覆盖/计数错误：" + result.Items + "/" + string.Join(",", result.Snapshots.Keys));
            foreach (var (name, data) in result.Snapshots) store.Write(name, data);
            using (var reader = Read(Envir.AccountPath))
            {
                reader.BaseStream.Position = 36; check(reader.ReadInt32() == 1, "英雄数量改变"); var actualHero = new HeroInfo(reader, Envir.Version, Envir.CustomVersion);
                check(actualHero.Equipment[0] == null && actualHero.HP == 567 && actualHero.MP == 678, "英雄其他状态改变");
                check(reader.ReadInt32() == 1, "账户数量改变"); var actual = new AccountInfo(reader, applyMaintenance: false); var character = actual.Characters.Single();
                check(actual.Gold == account.Gold && actual.Credit == account.Credit && actual.Storage[0] == null && actual.Storage[1].UniqueID == account.Storage[1].UniqueID, "仓库/账户金币被额外修改");
                check(character.Inventory[0].Slots[0] == null && character.Inventory[0].Slots[1].UniqueID == parent.Slots[1].UniqueID && character.Inventory[0].AddedStats[Stat.MaxDC] == 7, "嵌套槽清理破坏父物品/其他子物品");
                check(character.Inventory[1] == null && character.Equipment[0] == null && character.QuestInventory[0] == null && character.Trade[0] == null && character.CurrentRefine == null && character.TradeGold == 78, "角色格位/交易金币错误");
                var actualMail = character.Mail.Single(); check(actualMail.Items.Count == 1 && actualMail.Items[0].UniqueID == mail.Items[1].UniqueID && actualMail.Gold == 34567 && actualMail.Message == mail.Message, "邮件金币或非淘汰附件丢失");
                reader.ReadUInt64(); check(reader.ReadInt32() == 0, "未清理无结算拍卖");
            }
            using (var reader = Read(guildPath)) { var actual = new GuildInfo(reader); check(actual.StoredItems[0] == null && actual.StoredItems[1].UserId == 987654321 && actual.Gold == guild.Gold && actual.Level == guild.Level, "行会仓库归属/金币改变"); }
            using (var reader = Read(archivePath)) { reader.BaseStream.Position = 8; var actual = new CharacterInfo(reader, Envir.Version, Envir.CustomVersion); check(actual.Inventory[1] == null && actual.Mail[0].Gold == 34567 && actual.TradeGold == 78, "归档角色/附件清理失败"); }
            using (var reader = Read(goodsPath)) { reader.BaseStream.Position = 12; check(reader.ReadInt32() == 1 && new UserItem(reader, Envir.Version, Envir.CustomVersion).UniqueID == goods[1].UniqueID && reader.BaseStream.Position == reader.BaseStream.Length, "旧货数量或其他商品改变"); }
            void Rejected(string message)
            { Accounts(); try { EquipmentRetirementAssets.Prepare(store, [39]); throw new Exception("接受受保护资产：" + message); } catch (InvalidDataException) { check(true, message); } }
            auction.Sold = true; Rejected("已成交拍卖金币保护"); auction.Sold = false;
            auction.ItemType = MarketItemType.Auction; auction.CurrentBuyerIndex = role.Index; auction.CurrentBid = 200; Rejected("竞价金币保护"); auction.CurrentBuyerIndex = 0;
            account.Storage[0]!.RentalInformation = new() { OwnerName = "原主", ExpiryDate = DateTime.UtcNow.AddDays(1) }; Rejected("租赁装备保护");
        }
        finally { DatabaseStorage.Current = previous; }
    }
    private sealed class Memory : DatabaseStorage
    {
        private readonly Dictionary<string, byte[]> values = [];
        private static string Key(string name) => name.Replace('\\', '/').TrimStart('.', '/');
        public override bool Contains(string name) => values.ContainsKey(Key(name));
        public override Stream Read(string name) => new MemoryStream(values[Key(name)], false);
        public override void Write(string name, byte[] data) => values[Key(name)] = data;
        public override void Remove(string name) => values.Remove(Key(name));
        public override string[] List(string directory, string pattern) => values.Keys.Where(name => name.StartsWith(Key(directory) + "/", StringComparison.Ordinal) && name.EndsWith(pattern.TrimStart('*'), StringComparison.Ordinal)).ToArray();
    }
}
