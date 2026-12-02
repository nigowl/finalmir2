using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.Helpers;
using Server.Library.MirDatabase;
using Server.MirEnvir;

namespace VersionExport;

internal static class TemplateDatabase
{
    internal static void Create(ProjectPaths source, string target)
    {
        using var input = new DefinitionStore(source.Database);
        var currentDirectory = Directory.GetCurrentDirectory();
        byte[] world;
        try
        {
            // 原引擎读取依赖工作目录；只在已复制的模板内加载配置，不触碰源世界。
            Directory.SetCurrentDirectory(Path.Combine(target, "world"));
            Settings.Load();
            DatabaseStorage.Current = input;
            if (!Envir.Main.LoadDB()) throw new InvalidDataException("原引擎不能读取此世界。");
            world = input.WorldTemplate();
        }
        finally { DatabaseStorage.Current = null; Directory.SetCurrentDirectory(currentDirectory); }
        var runtime = Path.Combine(target, "runtime");
        Directory.CreateDirectory(runtime);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(runtime, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        using var output = new SqliteDatabaseStorage(Path.Combine(runtime, "mir2.sqlite3"));
        output.Transaction(() =>
        {
            output.Write("Server.MirDB", world);
            foreach (var name in new[] { ItemPriceRules.Snapshot, PublicShopCatalogRules.Snapshot, EquipmentSetRules.Snapshot })
                if (input.Contains(name)) output.Write(name, input.Bytes(name));
        });
    }

    private sealed class DefinitionStore : DatabaseStorage, IDisposable
    {
        private readonly SqliteConnection connection;
        private long definitionsEnd;
        private static string Key(string name) => name.Replace('\\', '/').TrimStart('.', '/');

        internal DefinitionStore(string path)
        {
            connection = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check";
            if (command.ExecuteScalar() as string != "ok") throw new InvalidDataException("源SQLite完整性检查失败。");
            var world = Bytes("Server.MirDB");
            using var reader = new BinaryReader(new MemoryStream(world));
            if (reader.ReadInt32() != Envir.Version || reader.ReadInt32() is < 0 or > Envir.CustomVersion)
                throw new InvalidDataException("世界格式与当前程序不匹配，请使用配套程序升级并正常保存后导出。");
        }

        public override bool Contains(string name)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM snapshots WHERE name=$name";
            command.Parameters.AddWithValue("$name", Key(name));
            return command.ExecuteScalar() != null;
        }

        internal byte[] Bytes(string name)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT data FROM snapshots WHERE name=$name";
            command.Parameters.AddWithValue("$name", Key(name));
            return command.ExecuteScalar() as byte[] ?? throw new InvalidDataException("缺少玩法快照：" + name);
        }

        public override Stream Read(string name) => Key(name) == "Server.MirDB"
            ? new DefinitionStream(Bytes(name), length => definitionsEnd = length) : new MemoryStream(Bytes(name), writable: false);

        internal byte[] WorldTemplate()
        {
            var bytes = Bytes("Server.MirDB");
            if (definitionsEnd <= 0 || definitionsEnd > bytes.Length) throw new InvalidDataException("世界定义边界无效。");
            using var stream = new MemoryStream(bytes, writable: false);
            stream.Position = definitionsEnd;
            using var reader = new BinaryReader(stream);
            if (stream.Position < stream.Length)
            {
                var count = reader.ReadInt32();
                if (count < 0 || count > Envir.Main.MapInfoList.Count) throw new InvalidDataException("领地快照数量无效。");
                for (var i = 0; i < count; i++) _ = new GTMap(reader);
                if (stream.Position != stream.Length) throw new InvalidDataException("世界含有未知尾部数据，未执行导出。");
            }
            // LoadDB只读取定义前缀；GT是启动时按地图重建并叠加行会归属的运行状态。
            var result = new byte[checked((int)definitionsEnd + sizeof(int))];
            Array.Copy(bytes, result, definitionsEnd);
            return result;
        }

        public override void Write(string name, byte[] data) => throw new InvalidOperationException("源数据库只读。");
        public override void Remove(string name) => throw new InvalidOperationException("源数据库只读。");
        public override string[] List(string directory, string pattern) => throw new NotSupportedException();
        public void Dispose() => connection.Dispose();
    }

    // 捕获原读取器消费的边界，避免另写一套世界二进制解析器或重新序列化玩法定义。
    private sealed class DefinitionStream(byte[] bytes, Action<long> consumed) : MemoryStream(bytes, writable: false)
    {
        protected override void Dispose(bool disposing) { if (disposing && CanRead) consumed(Position); base.Dispose(disposing); }
    }
}
