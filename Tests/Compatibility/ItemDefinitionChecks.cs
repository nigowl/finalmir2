using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Mir2.Management;
using Server;
using Server.ConsoleHost;
using Server.MirEnvir;

internal static class ItemDefinitionChecks
{
    public static void Run(Action<bool, string> check, string root)
    {
        var world = Envir.Main; var items = world.ItemInfoList.ToArray();
        var previousStorage = DatabaseStorage.Current; var directory = Directory.GetCurrentDirectory();
        var paths = new ProjectPaths(data: Path.Combine(root, "item-definitions")); Directory.CreateDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database);
        try
        {
            DatabaseStorage.Current = storage; Directory.SetCurrentDirectory(paths.World); world.ItemInfoList.Clear();
            var item = new ItemInfo { Index = 99802, Name = "属性检查剑", Type = ItemType.Weapon, Image = 57, Shape = 29,
                Price = 123, Weight = 20, Durability = 30000, Bind = BindMode.DontSell, ClassBased = true, CanAwakening = true };
            item.Stats[Stat.MinDC] = 2; item.Stats[Stat.MaxDC] = 20; world.ItemInfoList.Add(item);
            var definitions = new ItemDefinitions(new(paths, storage));
            ItemDefinition Read() => definitions.Read(item.Index);
            var before = Read(); before.Stats[Stat.MaxDC] = 99;
            check(item.Stats[Stat.MaxDC] == 20, "读取物品属性返回可写原对象");
            void Reject(Action<ItemDefinition> mutate)
            {
                var edit = Read(); mutate(edit); var version = Read().Version;
                try { definitions.Save(item.Index, edit); throw new Exception("接受无效物品属性"); }
                catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
                { check(Read().Version == version, "拒绝的属性编辑改变数据"); }
            }
            Reject(v => v.Id++); Reject(v => v.Version = "old"); Reject(v => v.InternalName = "改名");
            Reject(v => v.Name = "改显示名"); Reject(v => v.Image++); Reject(v => v.Shape++); Reject(v => v.Grade = ItemGrade.Legendary); Reject(v => v.Type = ItemType.Potion);
            Reject(v => v.StackSize = 999); Reject(v => v.RequiredClass = 0); Reject(v => v.RequiredGender = 0);
            Reject(v => v.RequiredType = (RequiredType)255); Reject(v => v.RequiredAmount = 256);
            Reject(v => v.Weight = 256); Reject(v => v.Durability = 65536); Reject(v => v.Stats = null!);
            Reject(v => v.Light = -1); Reject(v => v.Stats.Values = null!);
            Reject(v => v.ToolTip = null!); Reject(v => v.ToolTip = new string('字', 4001)); Reject(v => v.ToolTip = "说明\0");
            Reject(v => v.Stats[(Stat)254] = 1); Reject(v => v.Stats[Stat.MaxDC] = int.MaxValue);
            Reject(v => v.Stats[Stat.MinDC] = 21);
            var edit = Read(); edit.Stats[Stat.MaxDC] = 25; edit.Stats[Stat.MP] = 100;
            edit.ToolTip = "测试说明"; edit.RequiredAmount = 30; edit.RequiredClass = RequiredClass.Warrior;
            definitions.Save(item.Index, edit);
            check(item.Stats[Stat.MaxDC] == 25 && item.Stats[Stat.MP] == 100 && item.ToolTip == "测试说明" && item.RequiredAmount == 30,
                "物品属性未完整应用");
            check(item.Price == 123 && item.Bind == BindMode.DontSell && item.ClassBased && item.CanAwakening && item.StackSize == 1,
                "物品编辑改变未编辑的价格/绑定/变体/堆叠规则");
            check(Directory.GetFiles(Path.Combine(paths.Runtime, "backups"), "mir2.sqlite3", SearchOption.AllDirectories).Length > 0,
                "物品属性保存未备份完整数据库");
            var restored = JsonSerializer.Deserialize<ItemDefinition>(JsonSerializer.Serialize(Read()))!;
            check(restored.Stats[Stat.MP] == 100 && restored.Version == Read().Version, "属性管理契约往返失败");
            item.Stats[Stat.MinDC] = 30; item.Stats[Stat.MaxDC] = 25;
            var legacy = Read(); legacy.ToolTip = "保留原反向属性"; definitions.Save(item.Index, legacy);
            check(item.Stats[Stat.MinDC] == 30 && item.Stats[Stat.MaxDC] == 25, "编辑说明拒绝了未改动的旧反向属性");
            Reject(v => v.Stats[Stat.MaxDC] = 29);
            var saved = Read();
            using (var db = new SqliteConnection($"Data Source={paths.Database}"))
            {
                db.Open(); using var trigger = db.CreateCommand();
                trigger.CommandText = "CREATE TRIGGER reject_item BEFORE UPDATE ON snapshots WHEN NEW.name='Server.MirDB' BEGIN SELECT RAISE(ABORT,'item failure'); END";
                trigger.ExecuteNonQuery(); edit = Read(); edit.Stats[Stat.MaxDC] = 77;
                try { definitions.Save(item.Index, edit); throw new Exception("未上抛物品存储失败"); }
                catch (SqliteException) { check(Read().Version == saved.Version, "物品保存失败未回滚原属性"); }
                trigger.CommandText = "DROP TRIGGER reject_item"; trigger.ExecuteNonQuery();
            }
            using var stream = storage.Read("Server.MirDB");
            check(stream.Length > 0, "物品世界快照未保存");
        }
        finally
        {
            world.ItemInfoList.Clear(); world.ItemInfoList.AddRange(items);
            DatabaseStorage.Current = previousStorage; Directory.SetCurrentDirectory(directory);
        }
    }
}
