using System.Text.Json;
using Crystal.Native;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Mir2.Management;
using Server;
using Server.ConsoleHost;
using Server.Helpers;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

internal static class EquipmentSetChecks
{
    private sealed class Player : PlayerObject
    {
        public readonly List<Packet> Packets = [];
        public override void Enqueue(Packet packet) => Packets.Add(packet);
        public override void Broadcast(Packet packet) { }
    }
    private sealed class Hero(HeroInfo info, Player owner) : HeroObject(info, owner)
    {
        protected override void Load(CharacterInfo info, MirConnection connection)
        { Info = info; HInfo = (HeroInfo)info; Stats = new(); info.Mount = new MountInfo(this); }
        public override void Enqueue(Packet packet) { }
        public override void Broadcast(Packet packet) { }
    }

    internal static void Run(Action<bool, string> check, string root)
    {
        var world = Envir.Main; var oldItems = world.ItemInfoList.ToArray(); var oldCatalog = world.EquipmentSets;
        var oldStorage = DatabaseStorage.Current; var oldDirectory = Directory.GetCurrentDirectory(); var protocol = Packet.IsServer;
        var paths = new ProjectPaths(data: Path.Combine(root, "sets")); Directory.CreateDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database);
        try
        {
            Directory.SetCurrentDirectory(paths.World); DatabaseStorage.Current = storage; world.ItemInfoList.Clear(); world.EquipmentSets = new();
            var items = new[] { ItemType.Bracelet, ItemType.Ring, ItemType.Helmet, ItemType.Necklace, ItemType.Weapon }.Select((type, i) =>
                new ItemInfo { Index = 98001 + i, Name = "套装检查" + type, Type = type, Durability = 10000 }).ToArray();
            world.ItemInfoList.AddRange(items);
            var definition = new S.NewItemInfo { Info = items[0] }.GetPacketBytes().ToArray();
            var set = new EquipmentSetDefinition { Id = 1, Name = "检查套装", Items = items.Where(EquipmentSets.Supports).Select(item => item.Index).ToArray(), Bonuses = [
                new() { Pieces = 4, Stats = new() { [Stat.HP] = 20, [Stat.MaxDC] = 2, [Stat.HPDrainRatePercent] = 10 }, Effects = SpecialItemMode.Paralize },
                new() { Pieces = 6, Stats = new() { [Stat.HP] = 30 }, Effects = SpecialItemMode.Protection | SpecialItemMode.Revival | SpecialItemMode.Teleport }] };
            var settings = new EquipmentSetSettings(storage, new(paths, storage)); var initial = settings.Read();
            check(!storage.Contains(EquipmentSetRules.Snapshot), "只读套装管理写入默认配置");
            var document = settings.Save(new(new() { Sets = [set] }, initial.Version));
            check(document.Catalog.Sets.Single().Name == set.Name && Directory.GetFiles(Path.Combine(paths.Runtime, "backups"), "mir2.sqlite3", SearchOption.AllDirectories).Length > 0, "套装保存没有完整备份");
            check(definition.SequenceEqual(new S.NewItemInfo { Info = items[0] }.GetPacketBytes()), "套装改动破坏原物品定义布局");
            void Reject(EquipmentSetCatalog catalog)
            {
                try { EquipmentSetRules.Validate(catalog, world); throw new Exception("接受非法套装"); }
                catch (InvalidDataException) { check(true, "非法套装拒绝"); }
            }
            Reject(new() { Sets = [set with { Items = [..set.Items, items[^1].Index] }] });
            Reject(new() { Sets = [set with { Bonuses = [new() { Pieces = 7, Stats = new() { [Stat.HP] = 50 } }] }] });
            check(!EquipmentSets.Supports(new() { Type = ItemType.Armour }), "衣服进入配置套装");
            Reject(new() { Schema = 99 }); Reject(new() { Sets = [set, set] });
            Reject(new() { Sets = [set with { Items = [items[0].Index, 99999] }] });
            Reject(new() { Sets = [set with { Items = [items[0].Index, items[1].Index] }] });
            Reject(new() { Sets = [set with { Bonuses = [new() { Pieces = 5 }] }] });
            Reject(new() { Sets = [set with { Bonuses = [new() { Effects = SpecialItemMode.Blink }] }] });
            Reject(new() { Sets = [set with { Bonuses = [new() { Stats = new() { [Stat.GoldDropRatePercent] = 1 } }] }] });
            Reject(new() { Sets = [set with { Bonuses = [new() { Stats = new() { [Stat.HPDrainRatePercent] = 21 } }] }] });
            Reject(new() { Sets = [set with { Bonuses = [new() { Stats = new() { [Stat.HP] = -1 } }] }] });
            try { settings.Save(new(new(), initial.Version)); throw new Exception("接受旧版本配置"); }
            catch (InvalidOperationException) { check(world.EquipmentSets.Sets.Length == 1, "套装版本冲突改变配置"); }
            Mechanics(check, set, items);
            EquipmentSetEffectChecks.Run(check, set, items);
            Protocol(check, document.Catalog, items);
            world.EquipmentSets = EquipmentSetRules.Load(world); check(world.EquipmentSets.Sets.Single().Bonuses[1].Stats[Stat.HP] == 30, "套装SQLite读取丢奖励");
            using (var sql = new SqliteConnection($"Data Source={paths.Database}"))
            {
                sql.Open(); using var trigger = sql.CreateCommand();
                trigger.CommandText = "CREATE TRIGGER reject_sets BEFORE UPDATE ON snapshots WHEN NEW.name='settings/equipment-sets.json' BEGIN SELECT RAISE(ABORT,'set failure'); END"; trigger.ExecuteNonQuery();
                try { settings.Save(new(new(), settings.Read().Version)); throw new Exception("套装失败提交未上抛"); }
                catch (SqliteException) { check(world.EquipmentSets.Sets.Length == 1 && EquipmentSetRules.Load(world).Sets.Length == 1, "套装失败提交未回滚配置/SQLite"); }
                trigger.CommandText = "DROP TRIGGER reject_sets"; trigger.ExecuteNonQuery();
            }
            var future = "{\"Schema\":99,\"Sets\":[]}"u8.ToArray(); storage.Write(EquipmentSetRules.Snapshot, future);
            try { EquipmentSetRules.Load(world); throw new Exception("读取未知套装格式"); }
            catch (InvalidDataException) { using var stream = storage.Read(EquipmentSetRules.Snapshot); check(stream.Length == future.Length, "未知格式被覆盖"); }
        }
        finally
        {
            world.ItemInfoList.Clear(); world.ItemInfoList.AddRange(oldItems); world.EquipmentSets = oldCatalog;
            DatabaseStorage.Current = oldStorage; Directory.SetCurrentDirectory(oldDirectory); Packet.IsServer = protocol;
        }
    }

    private static void Mechanics(Action<bool, string> check, EquipmentSetDefinition set, ItemInfo[] items)
    {
        var world = Envir.Main;
        var player = new Player { Info = new CharacterInfo { Level = 20, HP = 100, MP = 100 }, Account = new AccountInfo(), Stats = new() };
        player.Info.Mount = new MountInfo(player);
        var hero = new Hero(new HeroInfo(new ClientPackets.NewHero { Name = "套装英雄" }) { Level = 20, HP = 100, MP = 100 }, player);
        foreach (var actor in new HumanObject[] { player, hero })
        {
            world.EquipmentSets = new(); actor.RefreshStats(); var hp = actor.Stats[Stat.HP]; var dc = actor.Stats[Stat.MaxDC];
            for (var i = 0; i < EquipmentSets.Slots.Append(EquipmentSlot.Weapon).Count(); i++)
            {
                var slot = EquipmentSets.Slots.Append(EquipmentSlot.Weapon).ElementAt(i); var info = items.Single(item => item.Type == EquipmentSets.Type(slot));
                actor.Info.Equipment[(int)slot] = new(info) { UniqueID = (ulong)(i + 1), CurrentDura = 10000, MaxDura = 10000 };
            }
            world.EquipmentSets = new() { Sets = [set] }; actor.RefreshStats();
            check(actor.Stats[Stat.HP] == hp + 50 && actor.Stats[Stat.MaxDC] == dc + 2 && actor.SpecialMode.HasFlag(SpecialItemMode.Teleport), "人物/英雄完整套装未累加或未生效");
            actor.HP = actor.Stats[Stat.HP]; actor.MP = actor.Stats[Stat.MP]; var mana = actor.MP; var health = actor.HP; actor.ChangeHP(-10);
            check(actor.HP == health && actor.MP == mana - 10, "套装护身未走实际蓝量抵伤");
            actor.MP = 0; actor.LastRevivalTime = -1; actor.HP = 1; actor.ChangeHP(-1);
            check(!actor.Dead && actor.HP == actor.Stats[Stat.HP] && actor.Info.Equipment[(int)EquipmentSlot.RingL].CurrentDura == 9000 && actor.LastRevivalTime > world.Time, "人物/英雄套装复活没有实际回血/耐久/共享冷却");
            actor.Info.Equipment[(int)EquipmentSlot.Weapon] = null!; actor.RefreshStats();
            check(actor.Stats[Stat.HP] == hp + 50 && actor.SpecialMode.HasFlag(SpecialItemMode.Revival) && actor.SpecialMode.HasFlag(SpecialItemMode.Protection), "卸武器不应改变6件奖励或效果");
            actor.Info.Equipment[(int)EquipmentSlot.Helmet] = null!; actor.RefreshStats();
            check(actor.Stats[Stat.HP] == hp + 20 && !actor.SpecialMode.HasFlag(SpecialItemMode.Protection) && actor.SpecialMode.HasFlag(SpecialItemMode.Paralize), "缺头盔仍激活6件或4件丢失");
            var left = actor.Info.Equipment[(int)EquipmentSlot.RingL]; var right = actor.Info.Equipment[(int)EquipmentSlot.RingR];
            left.CurrentDura = 0; actor.RefreshStats(); check(actor.Stats[Stat.HP] == hp && actor.SpecialMode == SpecialItemMode.None, "损坏戒指仍有奖励/效果");
            left.CurrentDura = 1000; right.UniqueID = left.UniqueID; check(!EquipmentSets.Active(set, 4, actor.Info.Equipment), "重复唯一编号凑双戒指"); right.UniqueID = 4;
            left.ExpireInfo = new() { ExpiryDate = DateTime.Now.AddSeconds(-1) }; check(!EquipmentSets.Active(set, 4, actor.Info.Equipment), "过期装备凑套装"); left.ExpireInfo = null!;
            actor.Info.Equipment[(int)EquipmentSlot.RingL] = actor.Info.Equipment[(int)EquipmentSlot.BraceletL];
            check(!EquipmentSets.Active(set, 4, actor.Info.Equipment), "手镯伪装戒指凑套装"); actor.Info.Equipment[(int)EquipmentSlot.RingL] = left;
            set.Enabled = false; actor.RefreshStats(); check(actor.Stats[Stat.HP] == hp, "停用套装未即时撤回奖励"); set.Enabled = true;
        }
        player.EnableEquipmentSets(); player.EnableEquipmentSets(); check(player.Packets.OfType<S.EquipmentSetsChanged>().Count() == 1, "重复请求套装反复下发");
    }

    private static void Protocol(Action<bool, string> check, EquipmentSetCatalog catalog, ItemInfo[] items)
    {
        Packet.IsServer = true;
        check(Packet.ReceivePacket(new ClientPackets.EquipmentSetsRequest().GetPacketBytes().ToArray(), out _) is ClientPackets.EquipmentSetsRequest, "套装能力请求往返失败");
        Packet.IsServer = false;
        var packet = (S.EquipmentSetsChanged)Packet.ReceivePacket(new S.EquipmentSetsChanged { Catalog = catalog }.GetPacketBytes().ToArray(), out var rest);
        check(rest.Length == 0 && JsonSerializer.Serialize(packet.Catalog) == JsonSerializer.Serialize(catalog) && (int)ServerPacketIds.EquipmentSetsChanged > (int)ServerPacketIds.ItemPriceChanged, "套装追加包丢字段或改变原包号");
        var state = new GameState();
        state.Apply(new S.UserInformation { ObjectID = 1, Class = MirClass.Warrior, Level = 20, Inventory = [], Equipment = new UserItem[14], QuestInventory = [] });
        foreach (var item in items) state.Apply(new S.NewItemInfo { Info = item });
        state.Apply(packet);
        var noSet = state.CalculateStats()[Stat.HP];
        foreach (var slot in EquipmentSets.Slots)
            state.User!.Equipment[(int)slot] = new(items.Single(item => item.Type == EquipmentSets.Type(slot))) { UniqueID = (ulong)slot + 1, CurrentDura = 10000, MaxDura = 10000 };
        check(state.CalculateStats()[Stat.HP] == noSet + 50, "客户端人物属性遗漏新套装");
        var lines = EquipmentSetPresentation.Lines(state.User!.Equipment[(int)EquipmentSlot.RingL], state.EquipmentSets, state.User.Equipment, state.Items).ToArray();
        check(lines.Count(line => line.Text.Contains("已激活")) == 2 && lines.Any(line => line.Text.Contains("手镯×2")), "详情漏套装成员/档位激活状态");
        state.User.Equipment[(int)EquipmentSlot.RingL] = null!;
        check(EquipmentSetPresentation.Lines(state.User.Equipment[(int)EquipmentSlot.RingR], state.EquipmentSets, state.User.Equipment, state.Items).Count(line => line.Text.Contains("未激活")) == 2, "穿脱回执后详情未反映套装失效");
        state.Apply(new S.LogOutSuccess()); check(state.EquipmentSets.Sets.Length == 0, "换角保留旧套装目录");
    }
}
