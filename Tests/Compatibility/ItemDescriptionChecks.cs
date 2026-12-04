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
                check(brief.Length is > 4 and <= 40 && !brief.Any(char.IsControl), "物品类型缺少简短单行介绍：" + type);
            }
            check(world.ItemInfoList.Select(ItemDescriptions.Default).Distinct().Count() > 25, "物品介绍未按真实类型区分");
            var custom = new ItemInfo { Index = 8000, Name = "自定义", ToolTip = "  保留原说明。\r\n第二行用途。\n" };
            world.ItemInfoList.Add(custom);
            check(ItemDescriptions.Brief(custom) == "保留原说明。", "首行简介错误或包含多行");
            check(ItemDescriptions.Default(new ItemInfo { Name = "大力手镯", Type = ItemType.Bracelet }).Contains("大力士"), "经典装备缺少专属介绍");
            var legacy = new ItemInfo { Index = 8001, Name = "铁剑", Type = ItemType.Weapon, ToolTip = "久经打磨的兵器，静候新的征途。" };
            world.ItemInfoList.Add(legacy);
            check(ItemDescriptions.NeedsUpdate(legacy) && ItemDescriptions.Brief(legacy).Contains("锤打成剑") && !ItemDescriptions.Brief(legacy).StartsWith("铁剑，"), "未识别旧自动通用说明或仍重复标题");
            var horn = new ItemInfo { Index = 8002, Name = "牛角戒指", Type = ItemType.Ring, ToolTip = "牛角戒指，助长攻击的戒指。" };
            horn.Stats[Stat.MaxDC] = 1; world.ItemInfoList.Add(horn);
            check(ItemDescriptions.NeedsUpdate(horn) && ItemDescriptions.Brief(horn) == "老水牛角制作的戒指，细密角纹温润古朴。", "未替换上一版属性式简介");
            var axe = new ItemInfo { Index = 8003, Name = "修罗", Type = ItemType.Weapon, ToolTip = "斧刃宽厚，适合近战强攻。" };
            world.ItemInfoList.Add(axe);
            check(ItemDescriptions.NeedsUpdate(axe) && ItemDescriptions.Brief(axe) == "修罗地狱中怪物使用过的武器。", "未更新上一版专属简介或误删名称意象");
            var edited = new ItemInfo { Index = 8004, Name = "牛角戒指", Type = ItemType.Ring, ToolTip = "牛角戒指，助长攻击的戒指。\n祖父留给我的旧物。" };
            edited.Stats[Stat.MaxDC] = 1; world.ItemInfoList.Add(edited);
            check(!ItemDescriptions.NeedsUpdate(edited) && ItemDescriptions.Text(edited) == edited.ToolTip, "把近似自动文案的手工说明误作旧文案覆盖");
            check(!ItemDescriptions.NeedsUpdate(custom) && ItemDescriptions.Text(custom) == custom.ToolTip, "覆盖了自定义多行说明");
            var hp = new ItemInfo { Name = "检查红药", Type = ItemType.Potion, Shape = 0 }; hp.Stats[Stat.HP] = 60;
            check(ItemDescriptions.Default(hp).Contains("逐渐恢复60点生命"), "药品简介未按真实恢复类型生成");
            hp.Shape = 1; hp.Stats[Stat.MP] = 20;
            check(ItemDescriptions.Default(hp).Contains("即时恢复60点生命、20点魔力"), "太阳水类简介与恢复方式不符");
            var stone = new ItemInfo { Name = "力量石", Type = ItemType.Stone }; stone.Stats[Stat.HP] = 100; stone.Stats[Stat.MP] = 100;
            check(ItemDescriptions.Default(stone).Contains("赤蓝双色") && !ItemDescriptions.Default(stone).Contains("攻击"), "力量石没有独立意象或错误暗示攻击属性");
            using (var resource = typeof(ItemDescriptions).Assembly.GetManifestResourceStream("Mir2.Shared.Localization.ItemDescriptions.zh-CN.json")!)
            {
                var catalog = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(resource)!;
                foreach (var (key, text) in catalog)
                    check(text.Length is > 4 and <= 40 && !text.Any(char.IsControl) && !text.StartsWith(key.Split('|')[1] + "，") &&
                        !text.Contains("助长") && !text.Contains("侧重"), "专属简介仍重复名称/属性或不适合短行：" + key);
            }
            var definitions = new WorldDefinitions(paths, null!);
            var expected = Enum.GetValues<ItemType>().Length + 3;
            check(definitions.PrepareItemDescriptions() == expected, "未完整补齐空说明");
            check(custom.ToolTip == "  保留原说明。\r\n第二行用途。\n" && world.ItemInfoList.All(item => item.Price == 123 || item.Index is >= 8000 and <= 8004), "改动了已有说明或物品属性");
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
