using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirEnvir;

internal static class EquipmentSetAudit
{
    internal static void Run(ProjectPaths paths, string output)
    {
        using var database = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = paths.Database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        database.Open(); using var command = database.CreateCommand();
        command.CommandText = "SELECT name,data FROM snapshots WHERE name='Server.MirDB' OR name IN ('settings/item-prices.json','settings/public-shop.json','settings/equipment-sets.json')";
        var snapshots = new Dictionary<string, byte[]>();
        using (var reader = command.ExecuteReader()) while (reader.Read()) snapshots.Add(reader.GetString(0), (byte[])reader[1]);
        var original = DatabaseStorage.Current;
        try
        {
            DatabaseStorage.Current = new Definitions(snapshots);
            if (!Envir.Main.LoadDB()) throw new InvalidDataException("不能读取当前版本装备。");
            File.WriteAllText(output, JsonSerializer.Serialize(new { Version = paths.VersionName,
                Equipment = Envir.Main.ItemInfoList.Count(item => item.IsEquipment),
                Document = new EquipmentSetSettings(null!, null!).Read() }, new JsonSerializerOptions {
                WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
        finally { DatabaseStorage.Current = original; }
    }
    private sealed class Definitions(Dictionary<string, byte[]> snapshots) : DatabaseStorage
    {
        private static string Key(string name) => name.Replace('\\', '/').TrimStart('.', '/');
        public override bool Contains(string name) => snapshots.ContainsKey(Key(name));
        public override Stream Read(string name) => new MemoryStream(snapshots[Key(name)], writable: false);
        public override void Write(string name, byte[] data) => throw new InvalidOperationException("装备整理为只读。");
        public override void Remove(string name) => throw new InvalidOperationException("装备整理为只读。");
        public override string[] List(string directory, string pattern) => throw new NotSupportedException();
    }
}
