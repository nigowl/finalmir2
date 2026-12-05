using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class GameplayRevisionChecks
{
    public static void PrepareUi(ProjectPaths paths)
    {
        if (!paths.Data.StartsWith("/private/tmp/mir2-gameplay-world.", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离回收版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("世界不能读取。"); world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts();
            if (world.AccountList.Any(account => account.AccountID == "RecycleMage")) throw new InvalidOperationException("夹具已存在。");
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "RecycleMage", Password = "Native123", Gold = 100000, CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
            var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = "回收验收", AccountInfo = account, Class = MirClass.Wizard, Gender = MirGender.Male, Level = 40, HP = 10000, MP = 10000,
                CurrentMapIndex = 172, BindMapIndex = 172, CurrentLocation = new(330, 330), BindLocation = new(330, 330), Inventory = new UserItem[80], Equipment = new UserItem[14], Heroes = new HeroInfo[1], CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
            var ids = new[] { 248, 242, 244, 259, 278, 248, 248, 248 };
            for (var i = 0; i < ids.Length; i++)
            {
                var item = world.CreateFreshItem(world.GetItemInfo(ids[i])); item.Identified = i != 5; item.EquipmentQuality = i == 6 ? EquipmentGrade.Supreme : EquipmentGrade.Normal;
                if (i == 7) item.AddedStats[Stat.MaxDC] = 1;
                role.Inventory[6 + i] = item;
            }
            account.Characters.Add(role); world.AccountList.Add(account); world.CharacterList.Add(role);
            PrepareEquipmentAutomation(paths, storage);
            foreach (var map in world.MapInfoList) map.Respawns.Clear();
            world.SaveDB(); world.SaveAccounts(); Console.WriteLine("PASS isolated recycle fixture: real 屠龙/炼狱/裁决, own-class/三修 and hidden/quality/enhanced protection.");
        }
        finally { DatabaseStorage.Current = null; }
    }
    private static void PrepareEquipmentAutomation(ProjectPaths paths, SqliteDatabaseStorage storage)
    {
        var world = Envir.Main;
        new WorldDefinitions(paths, null!).PrepareRepairWater(storage);
        var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "EquipScore", Password = "Native123", Gold = 1000000, CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
        var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = "评分验收", AccountInfo = account, Class = MirClass.Warrior, Gender = MirGender.Male, Level = 40, HP = 5000, MP = 5000,
            CurrentMapIndex = 172, BindMapIndex = 172, CurrentLocation = new(330, 330), BindLocation = new(330, 330), Inventory = new UserItem[80], Equipment = new UserItem[14], Heroes = new HeroInfo[1], CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
        UserItem Fresh(ItemInfo info, bool quality = false)
        {
            var item = world.CreateFreshItem(info); item.AddedStats.Clear(); item.Identified = true; item.EquipmentQuality = quality ? EquipmentGrade.Fine : EquipmentGrade.Normal;
            if (quality) item.AddedStats.Add(EquipmentAppraisal.Bonuses(item));
            return item;
        }
        var glove = world.ItemInfoList.Single(info => info.Name == "皮手套" && info.Type == ItemType.Bracelet);
        var wrist = world.ItemInfoList.Single(info => info.Name == "紧固手镯" && info.Type == ItemType.Bracelet);
        role.Inventory[6] = Fresh(glove, true);
        foreach (var slot in new[] { 5, 6 }) { role.Equipment[slot] = Fresh(wrist, true); role.Equipment[slot].CurrentDura = 0; }
        var ringModel = world.ItemInfoList.First(info => info.Type == ItemType.Ring && info.Set == ItemSet.None);
        UserItem Ring(string name, MirClass roleClass, int power)
        {
            var info = new ItemInfo { Index = ++world.ItemIndex, Name = name, Type = ItemType.Ring, Image = ringModel.Image, Price = 1000, Durability = 6000,
                RequiredClass = (RequiredClass)(1 << (int)roleClass), RequiredAmount = 1, Weight = 1, Stats = new Stats { [roleClass == MirClass.Wizard ? Stat.MaxMC : Stat.MaxDC] = power } };
            world.ItemInfoList.Add(info); return Fresh(info);
        }
        role.Equipment[7] = Ring("隔离强侧戒指", MirClass.Warrior, 10); role.Equipment[8] = Ring("隔离弱侧戒指", MirClass.Warrior, 1);
        role.Inventory[7] = Ring("隔离角色升级戒指", MirClass.Warrior, 4);
        role.Inventory[8] = Ring("隔离低分戒指", MirClass.Warrior, 2); role.Inventory[8].SoulBoundId = role.Index;
        role.Inventory[9] = Fresh(world.ItemInfoList.Single(RepairWater.IsItem)); role.Inventory[9].Count = 3;
        var hero = new HeroInfo(new ClientPackets.NewHero { Name = "评分英雄", Class = MirClass.Wizard, Gender = MirGender.Female })
            { Index = ++world.NextHeroID, Level = 40, HP = 5000, MP = 5000, CurrentMapIndex = 172, CurrentLocation = role.CurrentLocation, Equipment = new UserItem[14] };
        hero.Equipment[7] = Ring("隔离英雄强侧戒指", MirClass.Wizard, 10); hero.Equipment[8] = Ring("隔离英雄弱侧戒指", MirClass.Wizard, 1);
        foreach (var slot in new[] { 5, 6 }) { hero.Equipment[slot] = Fresh(wrist, true); hero.Equipment[slot].CurrentDura = 0; }
        role.Inventory[10] = Ring("隔离英雄升级戒指", MirClass.Wizard, 5);
        world.HeroList.Add(hero); role.Heroes[0] = hero; role.CurrentHeroIndex = hero.Index; role.HeroSpawned = true;
        role.IntelligentCreatures.Add(new UserIntelligentCreature(PetCompanions.Type(0, 9), 0) { petMode = IntelligentCreaturePickupMode.Automatic });
        account.Characters.Add(role); world.AccountList.Add(account); world.CharacterList.Add(role);
        var dropper = new AccountInfo { Index = ++world.NextAccountID, AccountID = "ScoreDrop", Password = "Native123", Gold = 10000, CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
        var peer = new CharacterInfo { Index = ++world.NextCharacterID, Name = "瞬移掉落", AccountInfo = dropper, Class = MirClass.Warrior, Level = 40, HP = 5000, MP = 5000,
            CurrentMapIndex = 172, BindMapIndex = 172, CurrentLocation = new(338, 330), BindLocation = new(338, 330), Inventory = new UserItem[80], Equipment = new UserItem[14], MaximumHeroCount = 1, Heroes = new HeroInfo[1], CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
        dropper.Characters.Add(peer); world.AccountList.Add(dropper); world.CharacterList.Add(peer);
    }
    public static void Stamp(ProjectPaths paths, string file)
    {
        Directory.SetCurrentDirectory(paths.World);
        using var db = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = db;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("世界不能读取。");
            var plan = JsonSerializer.Deserialize<GameplayWorldRevision.Plan>(File.ReadAllText(file))!;
            var maps = plan.Maps.Select(fix =>
            {
                var map = world.MapInfoList.Single(map => map.Index == fix.Id);
                if (GameplayWorldRevision.Hash(GameplayWorldRevision.Bytes(map.Save)) != fix.Before) throw new InvalidDataException("基线地图指纹不同。");
                GameplayWorldRevision.Change(map, fix); return fix with { After = GameplayWorldRevision.Hash(GameplayWorldRevision.Bytes(map.Save)) };
            }).ToArray();
            var quests = plan.Quests.Select(fix =>
            {
                var quest = world.QuestInfoList.Single(quest => quest.Index == fix.Id);
                if (GameplayWorldRevision.Hash(GameplayWorldRevision.Bytes(quest.Save)) != fix.Before) throw new InvalidDataException("基线任务指纹不同。");
                GameplayWorldRevision.Change(quest, fix); return fix with { After = GameplayWorldRevision.Hash(GameplayWorldRevision.Bytes(quest.Save)) };
            }).ToArray();
            File.WriteAllText(file, JsonSerializer.Serialize(plan with { Maps = maps, Quests = quests }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            Console.WriteLine("PASS stamped reviewed gameplay revision fingerprints without changing version data.");
        }
        finally { DatabaseStorage.Current = null; }
    }
    public static void Run(ProjectPaths paths)
    {
        if (!paths.Data.StartsWith("/private/tmp/mir2-gameplay-world.", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离玩法版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        var checks = 0;
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
        Dictionary<string, byte[]> Snapshots()
        { using var db = new SqliteConnection($"Data Source={paths.Database};Mode=ReadOnly"); db.Open(); using var command = db.CreateCommand(); command.CommandText = "SELECT name,data FROM snapshots"; using var reader = command.ExecuteReader(); var values = new Dictionary<string, byte[]>(); while (reader.Read()) values.Add(reader.GetString(0), (byte[])reader[1]); return values; }
        Dictionary<string, string> Files() => Directory.GetFiles(paths.World, "*", SearchOption.AllDirectories).ToDictionary(path => path, path => GameplayWorldRevision.Hash(File.ReadAllBytes(path)));
        void Same(Dictionary<string, byte[]> before, bool world = false)
        { var now = Snapshots(); Check(now.Count == before.Count && before.All(pair => world && pair.Key == "Server.MirDB" || now.TryGetValue(pair.Key, out var bytes) && pair.Value.SequenceEqual(bytes)), "其他存档或账户资产被改写"); }
        try
        {
            var world = Envir.Main; Check(world.LoadDB(), "世界不能读取"); var plan = GameplayWorldRevision.ReadPlan();
            var before = Snapshots(); var files = Files(); var preview = GameplayWorldRevision.Apply(paths, storage, true);
            Check(preview.Maps == plan.Maps.Length && preview.Quests == 2 && preview.Scripts == plan.Scripts.Length && preview.Spawns == 106, "修订清单数量异常");
            Same(before); Check(files.OrderBy(pair => pair.Key).SequenceEqual(Files().OrderBy(pair => pair.Key)), "预检改写脚本");
            // 注入提交失败，覆盖已写脚本的恢复和SQLite事务回滚。
            using (var db = new SqliteConnection($"Data Source={paths.Database}"))
            {
                db.Open(); using var command = db.CreateCommand(); command.CommandText = "CREATE TRIGGER reject_gameplay BEFORE INSERT ON snapshots WHEN NEW.name='Server.MirDB' BEGIN SELECT RAISE(ABORT,'gameplay rollback'); END"; command.ExecuteNonQuery();
                try { GameplayWorldRevision.Apply(paths, storage, false); throw new Exception("提交故障没有上抛"); }
                catch (SqliteException) { Check(true, "提交故障"); }
                finally { command.CommandText = "DROP TRIGGER reject_gameplay"; command.ExecuteNonQuery(); }
            }
            Same(before); Check(files.OrderBy(pair => pair.Key).SequenceEqual(Files().OrderBy(pair => pair.Key)), "失败后脚本未恢复");
            var mapBytes = world.MapInfoList.ToDictionary(map => map.Index, map => GameplayWorldRevision.Bytes(map.Save));
            var questBytes = world.QuestInfoList.ToDictionary(quest => quest.Index, quest => GameplayWorldRevision.Bytes(quest.Save));
            var result = GameplayWorldRevision.Apply(paths, storage, false);
            Check(File.Exists(Path.Combine(result.Backup, "mir2.sqlite3")) && Directory.Exists(Path.Combine(result.Backup, "world")), "完整备份缺失"); Same(before, true); Check(world.LoadDB(), "安装后不能读取");
            var revised = Snapshots()["Server.MirDB"]; var restored = revised;
            foreach (var map in world.MapInfoList)
            {
                var fix = plan.Maps.SingleOrDefault(fix => fix.Id == map.Index); var now = GameplayWorldRevision.Bytes(map.Save);
                Check(GameplayWorldRevision.Hash(now) == (fix?.After ?? GameplayWorldRevision.Hash(mapBytes[map.Index])), "未计划地图被改变");
                if (fix == null) continue;
                restored = ClassicEquipmentRevision.ReplaceItemBlock(restored, now, mapBytes[map.Index]);
                var terrain = new Map(new MapInfo { FileName = map.FileName }); Check(terrain.Load(), "地形不能读取");
                foreach (var spawn in map.Respawns.Where(spawn => spawn.Count > 0)) Check(terrain.GetRespawnCells(spawn).Count > 0, "仍有无效刷新");
                foreach (var spawn in fix.Spawns.Where(spawn => spawn.Monster == 0))
                {
                    using var reader = new BinaryReader(new MemoryStream(mapBytes[map.Index])); var old = new MapInfo(reader).Respawns.Single(old => old.RespawnIndex == spawn.Id);
                    var current = map.Respawns.Single(current => current.RespawnIndex == spawn.Id); current.Location = old.Location;
                    Check(GameplayWorldRevision.Bytes(current.Save).SequenceEqual(GameplayWorldRevision.Bytes(old.Save)), "修正坐标改变原刷新数量/时间/怪物");
                }
            }
            foreach (var quest in world.QuestInfoList)
            {
                var fix = plan.Quests.SingleOrDefault(fix => fix.Id == quest.Index); var now = GameplayWorldRevision.Bytes(quest.Save);
                Check(GameplayWorldRevision.Hash(now) == (fix?.After ?? GameplayWorldRevision.Hash(questBytes[quest.Index])), "未计划任务被改变");
                if (fix != null) restored = ClassicEquipmentRevision.ReplaceItemBlock(restored, now, questBytes[quest.Index]);
            }
            before["Server.MirDB"].AsSpan(36, 4).CopyTo(restored.AsSpan(36, 4)); Check(restored.SequenceEqual(before["Server.MirDB"]), "物品/怪物/NPC等无关世界原字节改变");
            Check(world.GetQuestInfo(150).ItemTasks.Any(task => task.Item.Index == 903 && task.Count == 1), "圣剑邪恶心脏仍被无效英文键吞掉");
            Check(world.GetQuestInfo(139).KillTasks.Any(task => task.Monster.Index == 411 && task.Count == 3) && world.GetQuestInfo(139).FixedRewards.Any(reward => reward.Item.Index == 1337 && reward.Count == 1), "赤红支线噬魂妖/圣水奖励引用未恢复");
            Check(world.GetQuestInfo(33).SelectRewards.Count == 2 && world.GetQuestInfo(45).FixedRewards.Any(reward => reward.Item.Index == 1337 && reward.Count == 3) && world.GetQuestInfo(92).SelectRewards.Count == 10 && world.GetQuestInfo(128).SelectRewards.Count == 10, "旧退役装备或圣水箱引用导致任务奖励消失");
            var sources = world.MapInfoList.Where(map => !map.NoFight && !map.NoDropMonster).SelectMany(map => map.Respawns).Where(spawn => spawn.Count > 0).Select(spawn => spawn.MonsterIndex).ToHashSet();
            string ReadDrop(string name) => File.ReadAllText(ProjectPaths.SafePath(Path.Combine(paths.World, "Envir/Drops"), name.Replace('\\', '/')));
            IEnumerable<DropInfo> Flatten(IEnumerable<DropInfo> drops) => drops.Where(drop => drop.BaseProbability > 0).SelectMany(drop => drop.GroupedDrop == null ? new[] { drop } : Flatten(drop.GroupedDrop));
            foreach (var (monsterId, itemIds) in new[] { (132, new[] { 1146 }), (128, new[] { 1159, 1160, 1161 }), (134, new[] { 1159, 1160, 1161 }), (322, new[] { 901 }) })
            {
                var monster = world.GetMonsterInfo(monsterId); var drops = Flatten(DropInfo.Parse(ReadDrop(monster.DropPath + ".txt"), monster.Name, read: ReadDrop)).ToArray();
                Check(sources.Contains(monsterId) && itemIds.All(id => drops.Any(drop => drop.Item?.Index == id && drop.QuestRequired)), "任务缺少真实活跃怪物或任务专用掉落");
            }
            var final = Snapshots(); var finalFiles = Files(); var again = GameplayWorldRevision.Apply(paths, storage, false);
            Check(again.Maps + again.Spawns + again.Exits + again.Quests + again.Scripts == 0 && again.Backup == "", "重复安装仍写入"); Same(final); Check(finalFiles.OrderBy(pair => pair.Key).SequenceEqual(Files().OrderBy(pair => pair.Key)), "重复安装改变脚本");
            // 指纹保护必须拒绝自定义，不留下半批提交。
            var first = plan.Scripts[0]; var file = ProjectPaths.SafePath(paths.World, first.File); var saved = File.ReadAllBytes(file); File.AppendAllText(file, "\n; 管理员自定义\n");
            try { GameplayWorldRevision.Apply(paths, storage, false); throw new Exception("覆盖了自定义脚本"); }
            catch (InvalidDataException) { Check(true, "自定义保护"); }
            finally { File.WriteAllBytes(file, saved); }
            Same(final); Console.WriteLine($"PASS {checks} gameplay world checks: readonly preview, terrain, preserved original bytes/assets, failure rollback, custom protection and idempotence.");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
