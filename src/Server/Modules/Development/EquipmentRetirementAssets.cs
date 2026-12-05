using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.ConsoleHost;

// 沿原模型定位物品，但只删原始字节中的格位/列表项，避免读写顺序规范化其他资产。
public static class EquipmentRetirementAssets
{
    public static (Dictionary<string, byte[]> Snapshots, int Items) Prepare(DatabaseStorage storage, HashSet<int> retired)
    {
        var output = new Dictionary<string, byte[]>(); var removed = 0; var world = Envir.Main;
        byte[] Read(string name) { using var stream = storage.Read(name); using var bytes = new MemoryStream(); stream.CopyTo(bytes); return bytes.ToArray(); }
        byte[] Encode(Action<BinaryWriter> save) { using var stream = new MemoryStream(); using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) save(writer); return stream.ToArray(); }
        void Version(BinaryReader reader)
        { if (reader.ReadInt32() != Envir.Version || reader.ReadInt32() != Envir.CustomVersion) throw new InvalidDataException("未知资产存档格式，未清理装备。"); }
        void Process(string name, Action<BinaryReader, Action<UserItem?, int, int, int, int>, List<(int Start, int End, byte[] Data)>> parse, int formatVersion = Envir.Version, int formatCustomVersion = Envir.CustomVersion)
        {
            var source = Read(name); using var stream = new MemoryStream(source); using var reader = new BinaryReader(stream); var edits = new List<(int Start, int End, byte[] Data)>();
            int Find(byte[] needle, int start, int end)
            {
                var offset = source.AsSpan(start, end - start).IndexOf(needle);
                if (offset < 0 || source.AsSpan(start + offset + 1, end - start - offset - 1).IndexOf(needle) >= 0) throw new InvalidDataException("资产物品位置无法唯一确认，未覆盖原存档。");
                return start + offset;
            }
            // presence为1的普通格、为0的嵌套槽，-1表示没有存在标记的列表项。
            void Item(UserItem? item, int start, int end, int presence, int trailing)
            {
                if (item == null) return;
                if (retired.Contains(item.ItemIndex))
                {
                    if (item.RentalInformation != null) throw new InvalidDataException("淘汰装备仍在租赁中，请先按原流程结清。");
                    var key = Encode(writer => { writer.Write(item.UniqueID); writer.Write(item.ItemIndex); }); var at = Find(key, start, end);
                    stream.Position = at; _ = new UserItem(reader, formatVersion, formatCustomVersion); var finish = (int)stream.Position + trailing;
                    if (finish > end || presence >= 0 && (at <= start || source[at - 1] != presence)) throw new InvalidDataException("物品容器标记不符，未覆盖原存档。");
                    edits.Add((presence < 0 ? at : at - 1, finish, presence < 0 ? [] : [(byte)(1 - presence)])); removed++; return;
                }
                foreach (var child in item.Slots) Item(child, start, end, 0, 0);
            }
            // 物品定位临时移动reader，容器遍历须恢复已解析记录的末尾。
            void PreservedItem(UserItem? item, int start, int end, int presence, int trailing)
            { var position = stream.Position; Item(item, start, end, presence, trailing); stream.Position = position; }
            parse(reader, PreservedItem, edits);
            if (edits.Count == 0) return;
            using var result = new MemoryStream(); var cursor = 0;
            foreach (var edit in edits.OrderBy(edit => edit.Start))
            { if (edit.Start < cursor) throw new InvalidDataException("物品清理范围重叠。"); result.Write(source.AsSpan(cursor, edit.Start - cursor)); result.Write(edit.Data); cursor = edit.End; }
            result.Write(source.AsSpan(cursor)); output.Add(name, result.ToArray());
        }
        void Character(CharacterInfo role, int start, int end, Action<UserItem?, int, int, int, int> item, List<(int Start, int End, byte[] Data)> edits, byte[] source)
        {
            foreach (var slots in new[] { role.Inventory, role.Equipment, role.QuestInventory, role.Trade, role.Refine })
                if (slots != null) foreach (var value in slots) item(value, start, end, 1, 0);
            item(role.CurrentRefine, start, end, 1, 0);
            foreach (var mail in role.Mail)
            {
                var roots = mail.Items.Count(value => retired.Contains(value.ItemIndex));
                foreach (var value in mail.Items) item(value, start, end, -1, 0);
                if (roots == 0) continue;
                var prefix = Encode(writer => { writer.Write(mail.MailID); writer.Write(mail.Sender); writer.Write(mail.RecipientIndex); writer.Write(mail.Message); writer.Write(mail.Gold); });
                var at = source.AsSpan(start, end - start).IndexOf(prefix);
                if (at < 0 || source.AsSpan(start + at + 1, end - start - at - 1).IndexOf(prefix) >= 0) throw new InvalidDataException("邮件位置无法唯一确认。");
                at += start + prefix.Length; var count = BitConverter.ToInt32(source, at);
                if (count < roots) throw new InvalidDataException("邮件物品计数不符。"); edits.Add((at, at + 4, BitConverter.GetBytes(count - roots)));
            }
        }
        if (storage.Contains(Envir.AccountPath))
        {
            world.BuffInfoList.Clear(); world.BuffInfoList.AddRange(BuffInfo.Load()); var source = Read(Envir.AccountPath);
            Process(Envir.AccountPath, (reader, item, edits) =>
            {
                Version(reader); reader.BaseStream.Position = 36; var count = reader.ReadInt32();
                for (var i = 0; i < count; i++)
                { var start = (int)reader.BaseStream.Position; var hero = new HeroInfo(reader, Envir.Version, Envir.CustomVersion); Character(hero, start, (int)reader.BaseStream.Position, item, edits, source); }
                count = reader.ReadInt32();
                for (var i = 0; i < count; i++)
                {
                    var start = (int)reader.BaseStream.Position; var account = new AccountInfo(reader, applyMaintenance: false); var end = (int)reader.BaseStream.Position;
                    foreach (var value in account.Storage) item(value, start, end, 1, 0);
                    foreach (var role in account.Characters) Character(role, start, end, item, edits, source);
                }
                reader.ReadUInt64(); var countAt = (int)reader.BaseStream.Position; count = reader.ReadInt32(); var kept = count;
                for (var i = 0; i < count; i++)
                {
                    var start = (int)reader.BaseStream.Position; var auction = new AuctionInfo(reader, Envir.Version, Envir.CustomVersion); var end = (int)reader.BaseStream.Position;
                    if (retired.Contains(auction.Item.ItemIndex))
                    {
                        if (auction.Sold || auction.ItemType == MarketItemType.Auction && auction.CurrentBuyerIndex != 0 && auction.CurrentBid > 0)
                            throw new InvalidDataException("淘汰装备仍有买卖金币待结清，未清理拍卖。");
                        if (auction.Item.RentalInformation != null) throw new InvalidDataException("拍卖物品仍在租赁中。");
                        edits.Add((start, end, [])); kept--; removed++;
                    }
                    else item(auction.Item, start, end, -1, 0);
                }
                if (kept != count) edits.Add((countAt, countAt + 4, BitConverter.GetBytes(kept)));
            });
        }
        foreach (var name in storage.List(Settings.GuildPath, "*.mgd"))
            Process(name, (reader, item, edits) => { var guild = new GuildInfo(reader); var end = (int)reader.BaseStream.Position; foreach (var stored in guild.StoredItems) item(stored?.Item, 0, end, 1, 8); });
        foreach (var name in storage.List(Settings.GoodsPath, "*.msd"))
        {
            var header = Read(name);
            if (header.Length < 16 || BitConverter.ToInt32(header, 0) != 9999) throw new InvalidDataException("旧货存档头未知。");
            var version = BitConverter.ToInt32(header, 4); var custom = BitConverter.ToInt32(header, 8);
            if (version is not (106 or 107 or Envir.Version) || custom < 0 || custom > Envir.CustomVersion) throw new InvalidDataException("旧货存档格式尚未核对。");
            Process(name, (reader, item, edits) =>
            {
                reader.BaseStream.Position = 12; var count = reader.ReadInt32(); var kept = count;
                for (var i = 0; i < count; i++)
                {
                    var start = (int)reader.BaseStream.Position; var value = new UserItem(reader, version, custom); var end = (int)reader.BaseStream.Position;
                    item(value, start, end, -1, 0); if (retired.Contains(value.ItemIndex)) kept--;
                }
                if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("旧货存档含未知尾部。");
                if (kept != count) edits.Add((12, 16, BitConverter.GetBytes(kept)));
            }, version, custom);
        }
        foreach (var name in storage.List(Envir.ArchivePath, "*.MirCA"))
        {
            var source = Read(name);
            Process(name, (reader, item, edits) => { Version(reader); var role = new CharacterInfo(reader, Envir.Version, Envir.CustomVersion); Character(role, 8, (int)reader.BaseStream.Position, item, edits, source); });
        }
        return (output, removed);
    }
}
