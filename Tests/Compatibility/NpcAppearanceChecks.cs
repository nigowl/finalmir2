using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class NpcAppearanceChecks
{
    public static void Run(Action<bool, string> check)
    {
        var world = Envir.Main; var npcs = world.NPCInfoList; var previous = DatabaseStorage.Current; var cwd = Directory.GetCurrentDirectory();
        var paths = new ProjectPaths(data: Path.Combine(Path.GetTempPath(), "mir2-npc-appearance-" + Guid.NewGuid().ToString("N")));
        foreach (var folder in new[] { paths.World, Path.Combine(paths.Assets, "maps"), Path.Combine(paths.Assets, "sounds"), Path.Combine(paths.Assets, "libraries", "NPC") }) Directory.CreateDirectory(folder);
        using var storage = new SqliteDatabaseStorage(paths.Database);
        try
        {
            DatabaseStorage.Current = storage; Directory.SetCurrentDirectory(paths.World);
            var pet = new NPCInfo { Index = 401, Name = "灵兽商人", FileName = PetCompanions.PetScript, Image = 8, MapIndex = 172, Location = new(325, 330) };
            var custom = new NPCInfo { Index = 1, Name = "自定义人物", FileName = "Custom", Image = 8 };
            world.NPCInfoList = [pet, custom];
            var definitions = new WorldDefinitions(paths, new AssetCatalog(paths));
            void Art(bool empty = false)
            {
                using var writer = new BinaryWriter(File.Create(Path.Combine(paths.Assets, "libraries/NPC/12.Lib")));
                writer.Write(2); writer.Write(42);
                for (var i = 0; i < 42; i++) writer.Write(8 + 42 * 4 + i * 18);
                for (var i = 0; i < 42; i++) { writer.Write((short)(empty && i == 41 ? 0 : 1)); writer.Write((short)1); writer.Write(0); writer.Write(new byte[5]); writer.Write(1); writer.Write((byte)1); }
            }
            Art(true);
            try { definitions.PrepareNpcAppearances(); throw new Exception("缺帧仍提交外观"); }
            catch (InvalidDataException) { check(pet.Image == 8, "素材验证失败改变外观"); }
            Art(); pet.Image = 13;
            try { definitions.PrepareNpcAppearances(); throw new Exception("覆盖自定义人物外观"); }
            catch (InvalidDataException) { check(pet.Image == 13, "覆盖人工外观"); }
            pet.Image = 8;
            world.SaveDB();
            using (var db = new SqliteConnection($"Data Source={paths.Database}"))
            {
                db.Open(); using var trigger = db.CreateCommand();
                trigger.CommandText = "CREATE TRIGGER reject_npc BEFORE UPDATE ON snapshots WHEN NEW.name='Server.MirDB' AND NEW.data != OLD.data BEGIN SELECT RAISE(ABORT,'npc failure'); END"; trigger.ExecuteNonQuery();
                try { definitions.PrepareNpcAppearances(); throw new Exception("提交错误未上抛"); }
                catch (SqliteException) { check(pet.Image == 8, "失败提交未回滚人物外观"); }
                trigger.CommandText = "DROP TRIGGER reject_npc"; trigger.ExecuteNonQuery();
            }
            check(definitions.PrepareNpcAppearances() == 1 && pet.Image == 12 && custom.Image == 8 && pet.MapIndex == 172 && pet.Location == new System.Drawing.Point(325, 330) && pet.FileName == PetCompanions.PetScript, "外观修订改变脚本/位置/自定义人物");
            var backups = Directory.GetDirectories(Path.Combine(paths.Runtime, "backups")).Length;
            check(definitions.PrepareNpcAppearances() == 0 && Directory.GetDirectories(Path.Combine(paths.Runtime, "backups")).Length == backups, "重复外观修订仍写入备份");
        }
        finally { world.NPCInfoList = npcs; DatabaseStorage.Current = previous; Directory.SetCurrentDirectory(cwd); Directory.Delete(paths.Data, true); }
    }
    public static async Task Runtime(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-npc-appearance-", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离人物外观版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        var runtime = new GameRuntime(paths, new AssetCatalog(paths));
        try
        {
            await runtime.Start(CancellationToken.None);
            var ids = await runtime.Invoke(() => Envir.Main.NPCs.Select(npc => npc.ObjectID).ToHashSet());
            var count = ids.Count;
            if (count == 0) throw new Exception("隔离世界未加载NPC。");
            for (var cycle = 0; cycle < 2; cycle++)
            {
                await runtime.Restart(CancellationToken.None);
                var current = await runtime.Invoke(() => Envir.Main.NPCs.Select(npc => npc.ObjectID).ToHashSet());
                if (current.Count != count || current.Overlaps(ids)) throw new Exception("重启仍保留上一轮NPC目标。");
                ids = current;
            }
            Console.WriteLine($"PASS two in-process restarts retain {count} current NPCs without stale targets.");
        }
        finally { await runtime.Stop(CancellationToken.None); DatabaseStorage.Current = null; }
    }
    public static void Prepare(ProjectPaths paths)
    {
        if (!paths.Data.Contains("/mir2-npc-appearance-", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离人物外观版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); Settings.Load(); Settings.MapPath = Path.Combine(paths.Assets, "maps");
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("隔离世界读取失败。");
            world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts(); world.Bounties = new(world); world.Bounties.Load();
            var definitions = new WorldDefinitions(paths, new AssetCatalog(paths));
            var before = world.NPCInfoList.Select(npc => definitions.ReadNpc(npc.Index)).ToArray();
            var count = definitions.PrepareNpcAppearances();
            if (count != 52 || definitions.PrepareNpcAppearances() != 0) throw new Exception("外观安装数量/幂等不符。");
            var after = world.NPCInfoList.Select(npc => definitions.ReadNpc(npc.Index)).ToArray();
            if (!before.Select(npc => npc with { Image = 0, Version = "" }).SequenceEqual(after.Select(npc => npc with { Image = 0, Version = "" }))) throw new Exception("外观安装改变了其他人物定义。");
            var conflicts = after.Where(a => after.Any(b => b.Id > a.Id && a.MapId == b.MapId && a.Image == b.Image && Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) <= 64)).ToArray();
            if (conflicts.Length != 0) throw new Exception("64格内仍有重复外观。");
            world.ReloadDrops();
            var original = world.MonsterInfoList.ToDictionary(monster => monster.Index, monster => string.Join('\n', monster.Drops.Where(drop => drop.Item?.Name is not (PetCompanions.PetFragment or PetCompanions.MountFragment)).Select(DropComposition.Line)));
            var townMap = new Map(world.MapInfoList.Single(map => map.FileName == "3"));
            if (!townMap.Load()) throw new Exception("隔离盟重地图加载失败。"); world.MapList.Add(townMap);
            var changes = definitions.PrepareCompanionPets(); if (changes != 478 || definitions.PrepareCompanionPets() != 0) throw new Exception("碎片安装数量/幂等不符：" + changes);
            world.ReloadDrops();
            foreach (var monster in world.MonsterInfoList)
            {
                if (original[monster.Index] != string.Join('\n', monster.Drops.Where(drop => drop.Item?.Name is not (PetCompanions.PetFragment or PetCompanions.MountFragment)).Select(DropComposition.Line))) throw new Exception("改变了原掉落：" + monster.Name);
                if (!monster.DropPath.StartsWith("Companions/Fragments/", StringComparison.Ordinal)) continue;
                foreach (var name in new[] { PetCompanions.PetFragment, PetCompanions.MountFragment })
                    if (monster.Drops.Single(drop => drop.Item?.Name == name).BaseProbability != PetCompanions.FragmentDropPercent(monster.Level) / 100m) throw new Exception("真实引擎碎片概率错误。");
            }
            if (world.AccountList.Any(account => account.AccountID == "NpcObserver")) throw new Exception("夹具账户已存在。");
            var town = world.MapInfoList.Single(map => map.FileName == "3");
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "NpcObserver", Password = "Native123", Gold = 100, CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
            var role = new CharacterInfo { Index = ++world.NextCharacterID, Name = "外观观察员", AccountInfo = account, Class = MirClass.Warrior, Gender = MirGender.Male, Level = 40, HP = 1000, MP = 1000, MaximumHeroCount = 5, Heroes = new HeroInfo[5],
                CurrentMapIndex = town.Index, BindMapIndex = town.Index, CurrentLocation = new(330, 327), BindLocation = new(330, 327), CreationDate = DateTime.UtcNow, CreationIP = "127.0.0.1" };
            account.Characters.Add(role); world.AccountList.Add(account); world.CharacterList.Add(role);
            world.SaveDB(); world.SaveAccounts();
            File.WriteAllText(Path.Combine(paths.Runtime, "npc-audit.json"), System.Text.Json.JsonSerializer.Serialize(new { Before = before, After = after, Npcs = count, Fragments = changes, ConflictPairs = conflicts.Length, Monsters = world.MonsterInfoList.Count(monster => monster.DropPath.StartsWith("Companions/Fragments/", StringComparison.Ordinal)) }));
            Console.WriteLine($"PASS {after.Length} NPCs, {count} appearances, zero local duplicates, 476 fragment tables, original drops and install idempotence.");
        }
        finally { DatabaseStorage.Current = null; }
    }

}
