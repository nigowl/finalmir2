using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirEnvir;

internal static class ItemDescriptionChecks
{
    public static void Run(Action<bool, string> check, string root)
    {
        var world = Envir.Main; var items = world.ItemInfoList; var previous = DatabaseStorage.Current;
        var cwd = Directory.GetCurrentDirectory();
        var paths = new ProjectPaths(data: Path.Combine(root, "item-descriptions")); Directory.CreateDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database);
        try
        {
            DatabaseStorage.Current = storage; Directory.SetCurrentDirectory(paths.World); world.ItemInfoList = [];
            foreach (var type in Enum.GetValues<ItemType>())
            {
                var item = new ItemInfo { Index = 5000 + (int)type, Name = "简介检查", Type = type, Price = 123, Image = 57 };
                world.ItemInfoList.Add(item);
                var brief = ItemDescriptions.Brief(item);
                check(brief.Length is > 4 and <= 20 && !brief.Any(char.IsControl), "物品类型缺少简短单行介绍：" + type);
            }
            check(world.ItemInfoList.Select(ItemDescriptions.Default).Distinct().Count() > 25, "物品介绍未按真实类型区分");
            var custom = new ItemInfo { Index = 8000, Name = "自定义", ToolTip = "  保留原说明。\r\n第二行用途。\n" };
            world.ItemInfoList.Add(custom);
            check(ItemDescriptions.Brief(custom) == "保留原说明。", "首行简介错误或包含多行");
            check(ItemDescriptions.Default(new ItemInfo { Name = "大力手镯", Type = ItemType.Bracelet }).Contains("大力士"), "经典装备缺少专属介绍");
            var definitions = new WorldDefinitions(paths, null!);
            var expected = Enum.GetValues<ItemType>().Length;
            check(definitions.PrepareItemDescriptions() == expected, "未完整补齐空说明");
            check(custom.ToolTip == "  保留原说明。\r\n第二行用途。\n" && world.ItemInfoList.All(item => item.Price == 123 || item == custom), "改动了已有说明或物品属性");
            var count = Directory.GetDirectories(Path.Combine(paths.Runtime, "backups")).Length;
            check(definitions.PrepareItemDescriptions() == 0 && Directory.GetDirectories(Path.Combine(paths.Runtime, "backups")).Length == count, "重复安装仍写库或产生备份");
            var saved = world.ItemInfoList.Select(item => item.ToolTip).ToArray();
            check(world.LoadDB() && world.ItemInfoList.Select(item => item.ToolTip).SequenceEqual(saved), "说明未按原存档字段完整保存");
            world.ItemInfoList[0].ToolTip = " \t"; world.SaveDB();
            using var db = new SqliteConnection("Data Source=" + paths.Database); db.Open(); using var sql = db.CreateCommand();
            sql.CommandText = "CREATE TRIGGER reject_descriptions BEFORE UPDATE ON snapshots WHEN NEW.name='Server.MirDB' AND NEW.data<>OLD.data BEGIN SELECT RAISE(ABORT,'description failure'); END";
            sql.ExecuteNonQuery();
            try { definitions.PrepareItemDescriptions(); throw new Exception("未报告说明写入失败"); }
            catch (SqliteException) { check(world.ItemInfoList[0].ToolTip == " \t", "写入失败未恢复原空白说明"); }
            finally { sql.CommandText = "DROP TRIGGER reject_descriptions"; sql.ExecuteNonQuery(); }
        }
        finally { world.ItemInfoList = items; DatabaseStorage.Current = previous; Directory.SetCurrentDirectory(cwd); }
    }
}
