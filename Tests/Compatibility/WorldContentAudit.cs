using System.Text.Json;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirEnvir;

internal static class WorldContentAudit
{
    public static void Run(ProjectPaths paths, string output)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = paths.Database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open(); using var command = db.CreateCommand(); command.CommandText = "SELECT data FROM snapshots WHERE name='Server.MirDB'";
        var data = (byte[])(command.ExecuteScalar() ?? throw new InvalidDataException("缺少世界定义。"));
        var original = DatabaseStorage.Current; var cwd = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(paths.World);
            DatabaseStorage.Current = new World(data);
            if (!Envir.Main.LoadDB()) throw new InvalidDataException("无法只读解析世界定义。");
            var world = Envir.Main;
            File.WriteAllText(output, JsonSerializer.Serialize(new {
                Items = world.ItemInfoList.Select(item => new { item.Index, item.Name, item.FriendlyName, Type = item.Type.ToString(), Grade = item.Grade.ToString(), Set = item.Set.ToString(),
                    RequiredClass = item.RequiredClass.ToString(), RequiredGender = item.RequiredGender.ToString(), RequiredType = item.RequiredType.ToString(), item.RequiredAmount,
                    item.Image, item.Shape, item.Price, item.Weight, item.Durability, item.ClassBased, item.LevelBased, Stats = item.Stats.Values.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value),
                    item.ToolTip, Brief = ItemDescriptions.Brief(item), ResolvedDescription = ItemDescriptions.Text(item), Definition = WithoutDescription(item), FullDefinition = ClassicEquipmentRevision.Hash(item), ArtDefinition = ClassicWorldEquipmentArt.TargetHash(item) }),
                Books = world.ItemInfoList.Where(item => item.Type == ItemType.Book).Select(item => new { item.Index, item.Name, item.Shape, Class = item.RequiredClass.ToString(), Bind = item.Bind.ToString(), item.RequiredAmount }),
                Magics = world.MagicInfoList.Select(magic => new { magic.Name, Spell = magic.Spell.ToString(), Id = (int)magic.Spell, magic.Level1, magic.Icon, magic.BaseCost, magic.Range }),
                Monsters = world.MonsterInfoList.Select(monster => new { monster.Index, monster.Name, monster.Level, monster.IsBoss, HP = monster.Stats[Stat.HP], monster.Experience, monster.DropPath }),
                Maps = world.MapInfoList.Select(map => new { map.Index, map.Title, map.FileName, map.NoFight, map.NoDropMonster,
                    Connections = map.Movements.Select(exit => new { exit.MapIndex, X = exit.Source.X, Y = exit.Source.Y, exit.ShowOnBigMap, exit.NeedHole, exit.NeedMove }),
                    SpawnDetails = map.Respawns.Select(spawn => new { spawn.RespawnIndex, spawn.MonsterIndex, X = spawn.Location.X, Y = spawn.Location.Y, spawn.Count, spawn.Spread, spawn.Delay, spawn.RandomDelay }),
                    Respawns = map.Respawns.Where(spawn => spawn.Count > 0).Select(spawn => spawn.MonsterIndex).Distinct(), Exits = map.Movements.Select(exit => exit.MapIndex).Distinct() }),
                Quests = world.QuestInfoList.Select(quest => new { quest.Index, quest.Name, quest.FileName, quest.Group, quest.TimeLimitInSeconds, Type = quest.Type.ToString(), quest.RequiredMinLevel, quest.RequiredMaxLevel, quest.RequiredQuest, quest.ExpReward, quest.GoldReward, Class = (byte)quest.RequiredClass, quest.KillMessage, quest.ItemMessage,
                    Kills = quest.KillTasks.Select(task => new { Monster = task.Monster.Index, task.Count, task.Message }),
                    Collect = quest.ItemTasks.Select(task => new { Item = task.Item.Index, task.Count, task.Message }),
                    quest.Description, quest.TaskDescription }),
                Npcs = world.NPCInfoList.Select(npc => new { npc.Index, npc.Name, npc.MapIndex, X = npc.Location.X, Y = npc.Location.Y, npc.FileName })
            }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            Console.WriteLine($"PASS readonly world content audit: {world.ItemInfoList.Count} items, {world.MagicInfoList.Count} skills, {world.NPCInfoList.Count} NPCs, {world.QuestInfoList.Count} quests.");
        }
        finally { DatabaseStorage.Current = original; Directory.SetCurrentDirectory(cwd); }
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
