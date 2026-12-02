using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.MirEnvir;

internal static class ItemNameAudit
{
    public static void Run(ProjectPaths paths, string output)
    {
        using var database = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = paths.Database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        database.Open(); using var command = database.CreateCommand();
        command.CommandText = "SELECT data FROM snapshots WHERE name='Server.MirDB'";
        var snapshot = (byte[])(command.ExecuteScalar() ?? throw new InvalidDataException("缺少世界快照。"));
        var original = DatabaseStorage.Current;
        try
        {
            DatabaseStorage.Current = new World(snapshot);
            if (!Envir.Main.LoadDB()) throw new InvalidDataException("无法读取世界定义。");
            var current = Envir.Main.ItemInfoList.ToArray();
            DatabaseStorage.Current = new World(File.ReadAllBytes(Path.Combine(paths.Import, "Crystal Database", "Server.MirDB")));
            if (!Envir.Main.LoadDB()) throw new InvalidDataException("无法读取原始参考定义。");
            var reference = Envir.Main.ItemInfoList.ToDictionary(item => item.Index);
            File.WriteAllText(output, JsonSerializer.Serialize(current.Select(item => new {
                item.Index, item.Name, item.FriendlyName, item.IsEquipment, CatalogIndex = item.CatalogItem.Index, Type = item.Type.ToString(), Class = item.RequiredClass.ToString(), Gender = item.RequiredGender.ToString(),
                item.Shape, item.Image, Bind = item.Bind.ToString(), Grade = item.Grade.ToString(), item.ToolTip, item.Durability, item.StackSize, Requirement = item.RequiredType.ToString(), item.RequiredAmount, item.ClassBased, item.LevelBased,
                Stats = item.Stats.Values.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value),
                Original = reference.TryGetValue(item.Index, out var source) ? new { source.Name, Type = source.Type.ToString(), source.Image,
                    source.Shape, Class = source.RequiredClass.ToString(), source.RequiredAmount } : null
            }), new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            Console.WriteLine($"PASS 只读物品命名清单：{current.Length}项，输出 {output}");
        }
        finally { DatabaseStorage.Current = original; }
    }

    private sealed class World(byte[] data) : DatabaseStorage
    {
        public override bool Contains(string name) => name.Replace('\\', '/').TrimStart('.', '/') == "Server.MirDB";
        public override Stream Read(string name) => Contains(name) ? new MemoryStream(data, writable: false) : throw new FileNotFoundException(name);
        public override void Write(string name, byte[] bytes) => throw new InvalidOperationException("命名检查只读。");
        public override void Remove(string name) => throw new InvalidOperationException("命名检查只读。");
        public override string[] List(string directory, string pattern) => [];
    }
}
