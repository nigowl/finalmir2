using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.MirEnvir;

internal static class WorldContentAudit
{
    public static void Run(ProjectPaths paths, string output)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = paths.Database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open(); using var command = db.CreateCommand(); command.CommandText = "SELECT data FROM snapshots WHERE name='Server.MirDB'";
        var data = (byte[])(command.ExecuteScalar() ?? throw new InvalidDataException("缺少世界定义。"));
        var original = DatabaseStorage.Current;
        try
        {
            DatabaseStorage.Current = new World(data);
            if (!Envir.Main.LoadDB()) throw new InvalidDataException("无法只读解析世界定义。");
            var world = Envir.Main;
            File.WriteAllText(output, JsonSerializer.Serialize(new {
                Items = world.ItemInfoList.Select(item => new { item.Index, item.Name, item.FriendlyName, Type = item.Type.ToString(), item.ToolTip, Definition = WithoutDescription(item) }),
                Books = world.ItemInfoList.Where(item => item.Type == ItemType.Book).Select(item => new { item.Index, item.Name, item.Shape, Class = item.RequiredClass.ToString(), Bind = item.Bind.ToString(), item.RequiredAmount }),
                Magics = world.MagicInfoList.Select(magic => new { magic.Name, Spell = magic.Spell.ToString(), Id = (int)magic.Spell, magic.Level1, magic.Icon, magic.BaseCost, magic.Range }),
                Monsters = world.MonsterInfoList.Select(monster => new { monster.Index, monster.Name, monster.Level, monster.IsBoss, monster.DropPath }),
                Maps = world.MapInfoList.Select(map => new { map.Index, map.Title, map.FileName, map.NoFight, map.NoDropMonster,
                    Respawns = map.Respawns.Where(spawn => spawn.Count > 0).Select(spawn => spawn.MonsterIndex).Distinct(), Exits = map.Movements.Select(exit => exit.MapIndex).Distinct() }),
                Quests = world.QuestInfoList.Select(quest => new { quest.Index, quest.Name, quest.FileName, Type = quest.Type.ToString(), quest.RequiredMinLevel, quest.RequiredMaxLevel, quest.RequiredQuest }),
                Npcs = world.NPCInfoList.Select(npc => new { npc.Index, npc.Name, npc.MapIndex, npc.FileName })
            }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            Console.WriteLine($"PASS readonly world content audit: {world.ItemInfoList.Count} items, {world.MagicInfoList.Count} skills, {world.NPCInfoList.Count} NPCs, {world.QuestInfoList.Count} quests.");
        }
        finally { DatabaseStorage.Current = original; }
    }
    private static string WithoutDescription(ItemInfo item)
    {
        var text = item.ToolTip;
        try
        {
            item.ToolTip = ""; using var bytes = new MemoryStream();
            using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) item.Save(writer);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes.ToArray()));
        }
        finally { item.ToolTip = text; }
    }
    private sealed class World(byte[] data) : DatabaseStorage
    {
        public override bool Contains(string name) => name.Replace('\\', '/').TrimStart('.', '/') == "Server.MirDB";
        public override Stream Read(string name) => Contains(name) ? new MemoryStream(data, writable: false) : throw new FileNotFoundException(name);
        public override void Write(string name, byte[] bytes) => throw new InvalidOperationException("内容检查只读。");
        public override void Remove(string name) => throw new InvalidOperationException("内容检查只读。");
        public override string[] List(string directory, string pattern) => [];
    }
}
