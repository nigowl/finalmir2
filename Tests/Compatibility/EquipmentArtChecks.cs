using System.IO.Compression;
using System.Text.Json;
using Client.MirObjects;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.Helpers;
using Server.MirEnvir;

internal static class EquipmentArtChecks
{
    internal static void Run(ProjectPaths paths)
    {
        if (!paths.Data.StartsWith("/private/tmp/mir2-equipment-art.", StringComparison.Ordinal)) throw new InvalidOperationException("仅允许隔离装备素材版本。");
        using var ownership = new FileStream(Path.Combine(paths.Data, ".server.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.SetCurrentDirectory(paths.World); using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        var checks = 0;
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
        // 快照含子目录，直接核对SQLite的全部键，不能漏掉账户/行会和设置。
        Dictionary<string, byte[]> All()
        {
            using var db = new SqliteConnection($"Data Source={paths.Database}"); db.Open(); using var cmd = db.CreateCommand(); cmd.CommandText = "SELECT name,data FROM snapshots";
            using var reader = cmd.ExecuteReader(); var result = new Dictionary<string, byte[]>(); while (reader.Read()) result.Add(reader.GetString(0), (byte[])reader[1]); return result;
        }
        Dictionary<string, string> Files() => Directory.GetFiles(paths.World, "*", SearchOption.AllDirectories).ToDictionary(file => file, file => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))));
        void Same(Dictionary<string, byte[]> before, params string[] excluded)
        { var now = All(); Check(before.Count == now.Count && before.Where(pair => !excluded.Contains(pair.Key)).All(pair => now[pair.Key].SequenceEqual(pair.Value)), "无关快照/资产改变"); }
        try
        {
            var world = Envir.Main; var before = All(); var files = Files(); var plan = ClassicWorldEquipmentArt.ReadPlan();
            var preview = ClassicWorldEquipmentArt.Apply(paths, storage, true);
            Check(preview.Items == 70 && preview.Sets == 18 && preview.Files > 0 && preview.Backup == "", "预检数量不符"); Same(before); Check(files.OrderBy(p => p.Key).SequenceEqual(Files().OrderBy(p => p.Key)), "预检改写脚本");
            var definitions = world.ItemInfoList.ToDictionary(item => item.Index, ClassicEquipmentRevision.Hash);
            var names = world.ItemInfoList.ToDictionary(item => item.Index, item => item.FriendlyName);
            var first = plan[0]; plan[0] = first with { Before = new string('0', 64) };
            try { ClassicWorldEquipmentArt.Apply(paths, storage, true); throw new Exception("接受未匹配的完整原指纹"); }
            catch (InvalidDataException) { Check(true, "自定义/错版指纹拒绝"); }
            finally { plan[0] = first; }
            Same(before);
            try { ClassicWorldEquipmentArt.Accessories(new() { Sets = [new() { Id = 1, Name = "只有7件", Items = [1, 2], Bonuses = [new() { Pieces = 7 }] }] }, world); throw new Exception("静默丢弃自定义7件奖励"); }
            catch (InvalidDataException) { Check(true, "保留仅7件的自定义套装"); }
            using (var db = new SqliteConnection($"Data Source={paths.Database}"))
            {
                db.Open(); using var command = db.CreateCommand(); command.CommandText = "CREATE TRIGGER reject_art BEFORE UPDATE ON snapshots WHEN NEW.name='settings/equipment-sets.json' BEGIN SELECT RAISE(ABORT,'art rollback'); END"; command.ExecuteNonQuery();
                try { ClassicWorldEquipmentArt.Apply(paths, storage, false); throw new Exception("注入失败未上抛"); }
                catch (SqliteException) { Check(true, "提交失败上抛"); }
                finally { command.CommandText = "DROP TRIGGER reject_art"; command.ExecuteNonQuery(); }
            }
            Same(before); Check(files.OrderBy(p => p.Key).SequenceEqual(Files().OrderBy(p => p.Key)), "事务失败没有还原脚本");
            var installed = ClassicWorldEquipmentArt.Apply(paths, storage, false); Check(File.Exists(Path.Combine(installed.Backup, "mir2.sqlite3")), "缺少完整备份");
            Same(before, "Server.MirDB", EquipmentSetRules.Snapshot); Check(world.LoadDB(), "新4/6规则不能读取迁移结果");
            foreach (var item in world.ItemInfoList)
            {
                Check(item.FriendlyName == names[item.Index], "更换图形导致显示名变化：" + item.Index);
                Check(ClassicEquipmentRevision.Hash(item) == (plan.SingleOrDefault(p => p.Id == item.Index)?.After ?? definitions[item.Index]), "目标指纹或未选装备改变：" + item.Index);
            }
            var oldCatalog = JsonSerializer.Deserialize<EquipmentSetCatalog>(before[EquipmentSetRules.Snapshot])!;
            foreach (var set in world.EquipmentSets.Sets)
            {
                var old = oldCatalog.Sets.Single(old => old.Id == set.Id);
                Check(set.Bonuses.All(bonus => bonus.Pieces is 4 or 6) && set.Items.All(id => EquipmentSets.Supports(world.GetItemInfo(id))), "仍计入武器/衣服/7件");
                Check(JsonSerializer.Serialize(set.Bonuses) == JsonSerializer.Serialize(old.Bonuses.Where(b => b.Pieces != 7)), "4/6件原奖励丢失");
            }
            var assets = new GameAssets(paths.Assets);
            foreach (var patch in plan)
            {
                var item = world.GetItemInfo(patch.Id);
                foreach (var library in new[] { "Items", "DNItems" }) Check(Visible(assets.Frame(library, item.Image)), $"图像透明：{patch.Name}/{library}");
                if (item.Type != ItemType.Weapon) continue;
                var role = item.RequiredClass switch { RequiredClass.Assassin => MirClass.Assassin, RequiredClass.Archer => MirClass.Archer, _ => MirClass.Warrior };
                foreach (var gender in new[] { MirGender.Male, MirGender.Female })
                foreach (var action in new[] { MirAction.Standing, MirAction.Walking, MirAction.Running, MirAction.Attack1, MirAction.Attack2, MirAction.Attack3, MirAction.Spell, MirAction.AttackRange1, MirAction.AttackRange2 })
                {
                    if (role == MirClass.Archer && action is MirAction.Attack1 or MirAction.Attack2) continue;
                    if (role == MirClass.Archer && action == MirAction.Attack3) continue;
                    if (role != MirClass.Archer && action is MirAction.AttackRange1 or MirAction.AttackRange2) continue;
                    var art = OriginalPlayerArt.Resolve(role, gender, 0, 0, item.Shape, action);
                    var frame = assets.FrameDefinitions(art.Body).Frames[OriginalPlayerArt.Animation(role, item.Shape, action)];
                    for (var direction = 0; direction < 8; direction++)
                    {
                        var frames = Enumerable.Range(0, frame.Count).Select(index => frame.Start + direction * frame.OffSet + index + art.WeaponOffset).ToArray();
                        Check(frames.Any(index => Visible(assets.Frame(art.Weapon, index))), $"武器整方向动作消失：{patch.Name}/{gender}/{action}/{direction}");
                    }
                }
            }
            var current = All(); var currentFiles = Files(); var again = ClassicWorldEquipmentArt.Apply(paths, storage, false);
            Check(again.Items + again.Sets + again.Files == 0 && again.Backup == "", "重复迁移仍写入"); Same(current); Check(currentFiles.OrderBy(p => p.Key).SequenceEqual(Files().OrderBy(p => p.Key)), "重复迁移改写脚本");
            Console.WriteLine($"PASS {checks} equipment art checks: full fingerprints, original assets/names, 4/6 migration, rollback, idempotence and unchanged assets.");
        }
        finally { DatabaseStorage.Current = null; }
    }
    private static bool Visible(byte[] frame)
    {
        if (frame.Length <= 8) return false;
        using var gzip = new GZipStream(new MemoryStream(frame, 8, frame.Length - 8), CompressionMode.Decompress); using var output = new MemoryStream(); gzip.CopyTo(output); var pixels = output.ToArray();
        return Enumerable.Range(0, pixels.Length / 4).Any(pixel => pixels[pixel * 4 + 3] != 0);
    }
}
