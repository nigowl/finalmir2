using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.Helpers;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class ClassicWorldChecks
{
    internal static void PrepareUi(ProjectPaths paths)
    {
        if (!paths.Data.StartsWith("/private/tmp/mir2-sets-classic.", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离套装界面版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("不能读取经典世界。");
            world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts();
            if (world.AccountList.Any(account => account.AccountID == "ClassicNative")) throw new InvalidOperationException("界面夹具已初始化。");
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "ClassicNative", Password = "Native123", Gold = 100_000,
                CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow };
            var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = "ClassicNative", AccountInfo = account, Class = MirClass.Warrior,
                Gender = MirGender.Male, Level = 65, HP = 10000, MP = 10000, CurrentMapIndex = 172, BindMapIndex = 172, CurrentLocation = new(330, 330), BindLocation = new(330, 330),
                Inventory = new UserItem[80], Equipment = new UserItem[14], Heroes = new HeroInfo[1], CreationIP = "127.0.0.1", CreationDate = DateTime.UtcNow };
            var hero = new HeroInfo(new ClientPackets.NewHero { Name = "苍月同伴", Class = MirClass.Warrior, Gender = MirGender.Male })
            { Index = ++world.NextHeroID, Level = 65, HP = 10000, MP = 10000, CurrentMapIndex = 172, CurrentLocation = role.CurrentLocation };
            world.HeroList.Add(hero); role.Heroes[0] = hero; role.CurrentHeroIndex = hero.Index; role.HeroSpawned = true; role.PMode = PetMode.MoveOnly;
            var set = world.EquipmentSets.Sets.Single(set => set.Name == "苍月套装");
            foreach (var slot in EquipmentSets.Slots)
            {
                var info = world.GetItemInfo(set.Items.First(id => world.GetItemInfo(id).Type == EquipmentSets.Type(slot)));
                role.Equipment[(int)slot] = world.CreateFreshItem(info); hero.Equipment[(int)slot] = world.CreateFreshItem(info);
            }
            var independentWeapon = world.GetItemInfo(2126) ?? throw new InvalidDataException("缺少苍月独立武器。");
            role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(independentWeapon);
            hero.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(independentWeapon);
            role.Equipment[(int)EquipmentSlot.Armour] = world.CreateFreshItem(world.GetItemInfo(343));
            account.Characters.Add(role); world.AccountList.Add(account); world.CharacterList.Add(role);
            foreach (var map in world.MapInfoList) map.Respawns.Clear();
            world.SaveDB(); world.SaveAccounts();
            Console.WriteLine("PASS isolated classic UI fixture: real 苍月 equipment/hero, original travel NPC and 27 sets.");
        }
        finally { DatabaseStorage.Current = null; }
    }

    internal static void Run(ProjectPaths paths)
    {
        if (!paths.Data.StartsWith("/private/tmp/mir2-classic-world.", StringComparison.Ordinal))
            throw new InvalidOperationException("只允许隔离经典世界版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        var checks = 0;
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
        Dictionary<string, string> Files() => Directory.GetFiles(paths.World, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
        Dictionary<string, byte[]> Snapshots()
        {
            using var db = new SqliteConnection($"Data Source={paths.Database};Mode=ReadOnly"); db.Open();
            using var command = db.CreateCommand(); command.CommandText = "SELECT name,data FROM snapshots";
            using var reader = command.ExecuteReader(); var result = new Dictionary<string, byte[]>();
            while (reader.Read()) result.Add(reader.GetString(0), (byte[])reader[1]); return result;
        }
        void Same(Dictionary<string, byte[]> expected, params string[] except)
        {
            var current = Snapshots();
            Check(expected.Keys.Except(except).Order().SequenceEqual(current.Keys.Except(except).Order()) &&
                expected.Where(pair => !except.Contains(pair.Key)).All(pair => pair.Value.SequenceEqual(current[pair.Key])), "无关存档或已有资产被改写");
        }
        try
        {
            var world = Envir.Main; Check(world.LoadDB(), "无法读取隔离世界");
            var before = Snapshots(); var files = Files(); var originalItems = world.ItemInfoList.ToDictionary(item => item.Index, ClassicEquipmentRevision.Hash);
            var scripts = Directory.GetFiles(Path.Combine(paths.World, "Envir"), "*.txt", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllText);
            var plan = ClassicWorldEquipment.Build(world);
            Check(plan.Items.Count == 50 && plan.Sets.Count == 27, "职业套缺失或重复新增");
            var patched = ClassicWorldRevision.PatchWorld(before["Server.MirDB"], plan.Items, out var maps);
            Check(maps == 134, "地图修订清单与隔离世界不符");
            CheckRaw(before["Server.MirDB"], patched, plan.Items.Count, Check);
            var preview = ClassicWorldRevision.Apply(paths, storage, true);
            Check(preview.Items == 50 && preview.Maps == 134 && preview.Sets == 27 && preview.Backup == "", "预检结果错误");
            Same(before); Check(files.OrderBy(pair => pair.Key).SequenceEqual(Files().OrderBy(pair => pair.Key)), "预检提前写脚本");
            using (var db = new SqliteConnection($"Data Source={paths.Database}"))
            {
                db.Open(); using var command = db.CreateCommand();
                command.CommandText = "CREATE TRIGGER reject_classic_sets BEFORE INSERT ON snapshots WHEN NEW.name='settings/equipment-sets.json' BEGIN SELECT RAISE(ABORT,'classic rollback'); END";
                command.ExecuteNonQuery();
                try { ClassicWorldRevision.Apply(paths, storage, false); throw new Exception("注入提交失败未上抛"); }
                catch (SqliteException) { Check(true, "数据库拒绝提交"); }
                finally { command.CommandText = "DROP TRIGGER reject_classic_sets"; command.ExecuteNonQuery(); }
            }
            Same(before); Check(files.OrderBy(pair => pair.Key).SequenceEqual(Files().OrderBy(pair => pair.Key)), "失败后未还原原脚本/新增文件");
            var installed = ClassicWorldRevision.Apply(paths, storage, false);
            Check(File.Exists(Path.Combine(installed.Backup, "mir2.sqlite3")) && Directory.Exists(Path.Combine(installed.Backup, "world")), "缺少完整备份");
            Same(before, "Server.MirDB", EquipmentSetRules.Snapshot);
            Check(world.LoadDB(), "安装后世界不能读取");
            Check(originalItems.All(pair => ClassicEquipmentRevision.Hash(world.GetItemInfo(pair.Key)) == pair.Value), "原有物品属性/名称/资源被改写");
            Check(world.EquipmentSets.Sets.Length == 27 && world.EquipmentSets.Sets.All(set => set.Enabled), "套装未实际启用");
            IEnumerable<int> DropItems(IEnumerable<DropInfo> drops) => drops.Where(drop => drop.BaseProbability > 0 && !drop.QuestRequired)
                .SelectMany(drop => drop.GroupedDrop != null ? DropItems(drop.GroupedDrop) : drop.Item == null ? [] : new[] { drop.Item.Index });
            foreach (var (id, rules) in plan.Drops)
            {
                var monster = world.GetMonsterInfo(id);
                string ReadDrop(string name) => File.ReadAllText(ProjectPaths.SafePath(Path.Combine(paths.World, "Envir/Drops"), name.Replace('\\', '/')));
                var actual = DropItems(DropInfo.Parse(ReadDrop((monster.DropPath.Length == 0 ? monster.Name : monster.DropPath) + ".txt"), monster.Name, read: ReadDrop)).ToHashSet();
                Check(rules.Keys.All(actual.Contains), "指引中的怪物实际不掉套装部件：" + monster.Name);
            }
            foreach (var set in world.EquipmentSets.Sets)
            {
                var equipment = new UserItem[14];
                foreach (var slot in EquipmentSets.Slots.Take(set.Bonuses.Max(bonus => bonus.Pieces)))
                    equipment[(int)slot] = new(world.GetItemInfo(set.Items.First(id => world.GetItemInfo(id).Type == EquipmentSets.Type(slot))))
                    { UniqueID = (ulong)slot + 1, CurrentDura = ushort.MaxValue };
                Check(set.Bonuses.All(bonus => EquipmentSets.Active(set, bonus.Pieces, equipment)), "套装不能实际组成：" + set.Name);
                var lines = Crystal.Native.EquipmentSetPresentation.Lines(equipment[(int)EquipmentSlot.RingL], world.EquipmentSets, equipment, world.ItemInfoList.ToDictionary(item => item.Index)).ToArray();
                Check(lines.Any(line => line.Text.StartsWith(set.Name, StringComparison.Ordinal)) && lines.Count(line => line.Text.Contains("已激活")) >= set.Bonuses.Length, "装备详情缺少套装名称/激活奖励");
            }
            foreach (var (file, source) in scripts.Where(pair => pair.Key.Contains("/NPCs/", StringComparison.Ordinal) || pair.Key.Contains("/SystemScripts/", StringComparison.Ordinal)))
            {
                var after = File.ReadAllText(file); var visible = after.Split("; FinalMir2 classic travel guide v1")[0]
                    .Replace("<查看 修行去处/@CLASSICROUTES>  <查看 套装线索/@CLASSICSETS>\n", "");
                string Markers(string value) => string.Join("\n", Regex.Matches(value, @"/@[^<>]+(?=>)|<\$[^<>]+>|(?m)^[ \t]*#[^\r\n]+|(?m)^[ \t]*\[@[^\r\n]+").Select(match => match.Value.Trim()));
                Check(Markers(source) == Markers(visible), "NPC跳转/变量/指令改变：" + file);
                Check(ClassicWorldCopy.Rewrite(after, ChineseWorldText.Load()) == after, "文案重复修订不稳定：" + file);
            }
            var final = Snapshots(); var finalFiles = Files();
            var again = ClassicWorldRevision.Apply(paths, storage, false);
            Check(again.Items + again.Maps + again.Sets + again.Files == 0 && again.Backup == "", "重复安装仍有写入");
            Same(final); Check(finalFiles.OrderBy(pair => pair.Key).SequenceEqual(Files().OrderBy(pair => pair.Key)), "重复安装修改文件");
            Check(ClassicWorldMaps.Title(new() { FileName = "5", Title = "自定岛屿" }) == "自定岛屿" && ClassicWorldCopy.Notice("自定公告") == "自定公告", "自定义标题或公告被覆盖");
            Check(!File.ReadAllText(Path.Combine(paths.World, "Envir/Notice.txt")).Contains("LOMCN", StringComparison.OrdinalIgnoreCase), "公告仍残留测试社区");
            Console.WriteLine($"PASS {checks} classic world checks: readonly preview, byte preservation, rollback, 27 working sets/tooltips, NPC markers and idempotence.");
        }
        finally { DatabaseStorage.Current = null; }
    }

    private static void CheckRaw(byte[] before, byte[] after, int added, Action<bool, string> check)
    {
        (byte[] Header, byte[][] Maps, byte[][] Items, byte[] Tail) Read(byte[] data)
        {
            using var stream = new MemoryStream(data); using var reader = new BinaryReader(stream);
            var header = reader.ReadBytes(40); var maps = new List<byte[]>(); var count = reader.ReadInt32();
            for (var i = 0; i < count; i++)
            {
                var start = (int)stream.Position; reader.ReadInt32(); reader.ReadString(); var title = (int)stream.Position; reader.ReadString(); var end = (int)stream.Position;
                stream.Position = start; _ = new MapInfo(reader); var finish = (int)stream.Position;
                maps.Add(data[start..title].Concat(data[end..finish]).ToArray());
            }
            var items = new List<byte[]>(); count = reader.ReadInt32();
            for (var i = 0; i < count; i++) { var start = (int)stream.Position; _ = new ItemInfo(reader, Envir.Version, Envir.CustomVersion); items.Add(data[start..(int)stream.Position]); }
            return (header, maps.ToArray(), items.ToArray(), data[(int)stream.Position..]);
        }
        var old = Read(before); var current = Read(after);
        check(old.Header[..12].SequenceEqual(current.Header[..12]) && old.Header[16..].SequenceEqual(current.Header[16..]), "世界头部其他计数器改变");
        check(old.Maps.Length == current.Maps.Length && old.Maps.Zip(current.Maps).All(pair => pair.First.SequenceEqual(pair.Second)), "地图连接/规则/刷新点改变");
        check(current.Items.Length == old.Items.Length + added && old.Items.Zip(current.Items).All(pair => pair.First.SequenceEqual(pair.Second)), "原物品二进制改变");
        check(old.Tail.SequenceEqual(current.Tail), "怪物/NPC/任务等其他世界字节改变");
    }
}
