using System.Security.Cryptography;
using System.Text;
using Mir2.Hosting;
using Microsoft.Data.Sqlite;
using Server;
using Server.ConsoleHost;
using Server.Helpers;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class EquipmentRetirementChecks
{
    internal static void Run(ProjectPaths paths)
    {
        if (!paths.Data.StartsWith("/private/tmp/mir2-equipment-art.", StringComparison.Ordinal)) throw new InvalidOperationException("只允许隔离装备审计版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        var checks = 0; void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
        var world = Envir.Main; var ids = EquipmentRetirement.ReadPlan().Select(patch => patch.Id).ToHashSet();
        Dictionary<string, byte[]> All()
        { using var db = new SqliteConnection($"Data Source={paths.Database}"); db.Open(); using var cmd = db.CreateCommand(); cmd.CommandText = "SELECT name,data FROM snapshots"; using var reader = cmd.ExecuteReader(); var result = new Dictionary<string, byte[]>(); while (reader.Read()) result.Add(reader.GetString(0), (byte[])reader[1]); return result; }
        Dictionary<string, string> Files() => Directory.GetFiles(paths.World, "*", SearchOption.AllDirectories).ToDictionary(path => path, path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
        void Same(Dictionary<string, byte[]> before, params string[] excluded)
        { var now = All(); Check(now.Count == before.Count && before.Where(pair => !excluded.Contains(pair.Key)).All(pair => now[pair.Key].SequenceEqual(pair.Value)), "快照/金币等无关数据改变"); }
        void LoadAssets()
        { world.GameshopLog.Clear(); world.BuffInfoList.Clear(); world.BuffInfoList.AddRange(BuffInfo.Load()); world.LoadAccounts(); world.LoadGuilds(); }
        Dictionary<string, string> Canonical(bool clean)
        {
            bool Drop(UserItem? item)
            {
                if (item == null) return false; if (ids.Contains(item.ItemIndex)) return true;
                for (var i = 0; i < item.Slots.Length; i++) if (Drop(item.Slots[i])) item.Slots[i] = null!; return false;
            }
            void Slots(UserItem[] values) { for (var i = 0; i < values.Length; i++) if (Drop(values[i])) values[i] = null!; }
            void Role(CharacterInfo role)
            {
                foreach (var values in new[] { role.Inventory, role.Equipment, role.QuestInventory, role.Trade, role.Refine }) Slots(values);
                if (Drop(role.CurrentRefine)) role.CurrentRefine = null!;
                foreach (var mail in role.Mail) mail.Items.RemoveAll(item => Drop(item));
            }
            var result = new Dictionary<string, string>();
            void Hash(string key, Action<BinaryWriter> save)
            { using var stream = new MemoryStream(); using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) save(writer); result.Add(key, Convert.ToHexString(SHA256.HashData(stream.ToArray()))); }
            foreach (var hero in world.HeroList) { if (clean) Role(hero); Hash("hero:" + hero.Index, hero.Save); }
            foreach (var account in world.AccountList) { if (clean) { Slots(account.Storage); foreach (var role in account.Characters) Role(role); } Hash("account:" + account.Index, account.Save); }
            foreach (var guild in world.GuildList)
            { if (clean) for (var i = 0; i < guild.StoredItems.Length; i++) if (Drop(guild.StoredItems[i]?.Item)) guild.StoredItems[i] = null!; Hash("guild:" + guild.GuildIndex, guild.Save); }
            foreach (var auction in world.Auctions) if (!clean || !Drop(auction.Item)) Hash("auction:" + auction.AuctionID, auction.Save);
            return result;
        }
        try
        {
            Check(world.LoadDB(), "无法读取隔离世界"); EquipmentRetirementContainerChecks.Run(Check); LoadAssets(); var expected = Canonical(true);
            var before = All(); var files = Files(); var beforeItems = world.ItemInfoList.ToDictionary(item => item.Index, ClassicEquipmentRevision.Hash);
            var changedAssets = EquipmentRetirementAssets.Prepare(storage, ids); var allowed = changedAssets.Snapshots.Keys.Select(name => name.Replace('\\', '/').TrimStart('.', '/')).Append("Server.MirDB").Append(ItemPriceRules.Snapshot).Append(PublicShopCatalogRules.Snapshot).ToArray();
            var preservedReferences = files.Keys.Select(path => (Path: path, Lines: File.ReadAllLines(path).Where(line => line.Contains("坚韧华剑", StringComparison.Ordinal) || line.Contains("ToughHoaSword", StringComparison.Ordinal)).ToArray())).Where(pair => pair.Lines.Length > 0).ToArray();
            var preview = EquipmentRetirement.Apply(paths, storage, true);
            Check(preview.Definitions == 173 && preview.Assets > 0 && preview.Backup == "", "淘汰预检数量错误"); Same(before); Check(files.OrderBy(p => p.Key).SequenceEqual(Files().OrderBy(p => p.Key)), "预检修改了脚本");
            using (var db = new SqliteConnection($"Data Source={paths.Database}"))
            {
                db.Open(); using var command = db.CreateCommand(); command.CommandText = "CREATE TRIGGER reject_retirement BEFORE UPDATE ON snapshots WHEN NEW.name='Server.MirDB' BEGIN SELECT RAISE(ABORT,'retirement rollback'); END"; command.ExecuteNonQuery();
                try { EquipmentRetirement.Apply(paths, storage, false); throw new Exception("注入失败未上抛"); }
                catch (SqliteException) { Check(true, "提交失败上抛"); }
                finally { command.CommandText = "DROP TRIGGER reject_retirement"; command.ExecuteNonQuery(); }
            }
            Same(before); Check(files.OrderBy(p => p.Key).SequenceEqual(Files().OrderBy(p => p.Key)), "失败未完整恢复脚本");
            var installed = EquipmentRetirement.Apply(paths, storage, false); Check(File.Exists(Path.Combine(installed.Backup, "mir2.sqlite3")), "没有完整备份"); Same(before, allowed);
            Check(preservedReferences.All(pair => pair.Lines.All(line => File.ReadAllLines(pair.Path).Contains(line))), "同名保留装备的脚本引用被删除");
            Check(world.LoadDB(), "淘汰后世界不能读取"); LoadAssets(); var actual = Canonical(false);
            Check(expected.OrderBy(p => p.Key).SequenceEqual(actual.OrderBy(p => p.Key)), "角色、英雄、仓库、邮件、行会或非淘汰资产发生额外变化");
            Check(world.ItemInfoList.Count == beforeItems.Count - 173 && world.ItemInfoList.All(item => ClassicEquipmentRevision.Hash(item) == beforeItems[item.Index]), "保留装备定义被改写");
            Check(!world.ItemInfoList.Any(item => ids.Contains(item.Index)) && world.EquipmentSets.Sets.Length == 27, "淘汰装备残留或职业套缺失");
            var again = EquipmentRetirement.Apply(paths, storage, false); Check(again.Definitions + again.Assets + again.Snapshots + again.Files == 0 && again.Backup == "", "重复淘汰仍有写入");
            Console.WriteLine($"PASS {checks} equipment retirement checks: {installed.Definitions} definitions, {installed.Assets} old instances, preview/rollback, exact retained entity hashes and idempotence.");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
