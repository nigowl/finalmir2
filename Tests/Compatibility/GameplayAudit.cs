using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Client.MirObjects;
using Microsoft.Data.Sqlite;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class GameplayAudit
{
    internal static void Run(ProjectPaths paths, string output)
    {
        var before = DatabaseStorage.Current; var cwd = Directory.GetCurrentDirectory();
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = paths.Database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()); db.Open();
        using var command = db.CreateCommand(); command.CommandText = "SELECT name,data FROM snapshots WHERE name='Server.MirDB' OR name LIKE 'settings/%'";
        using var reader = command.ExecuteReader(); var snapshots = new Dictionary<string, byte[]>(); while (reader.Read()) snapshots.Add(reader.GetString(0), (byte[])reader[1]);
        try
        {
            Directory.SetCurrentDirectory(paths.World); DatabaseStorage.Current = new ReadOnly(snapshots);
            Settings.MapPath = Path.Combine(paths.Assets, "maps");
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("无法读取当前版本世界。"); Settings.LoadEXP();
            var definitionErrors = new List<object>();
            foreach (var quest in world.QuestInfoList)
            {
                var file = ProjectPaths.SafePath(Path.Combine(paths.World, "Envir/Quests"), quest.FileName.Replace('\\', '/') + ".txt");
                if (!File.Exists(file)) { definitionErrors.Add(new { Quest = quest.Index, Section = "File", Line = quest.FileName }); continue; }
                var section = "";
                foreach (var raw in File.ReadLines(file))
                {
                    var line = raw.Trim();
                    if (line.StartsWith('[')) { section = line.ToUpperInvariant(); continue; }
                    if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith(';')) continue;
                    if (section is "[@FIXEDREWARDS]" or "[@SELECTREWARDS]")
                    {
                        var rewards = new List<QuestItemReward>(); quest.ParseReward(rewards, line);
                        if (rewards.Count == 0) definitionErrors.Add(new { Quest = quest.Index, Section = section, Line = line });
                    }
                    if ((section is "[@ITEMTASKS]" or "[@CARRYITEMS]") && quest.ParseItem(line) == null || section == "[@KILLTASKS]" && quest.ParseKill(line) == null)
                        definitionErrors.Add(new { Quest = quest.Index, Section = section, Line = line });
                }
            }
            var missingDrops = new List<int>(); var dropErrors = new List<string>();
            string ReadDrop(string name) => File.ReadAllText(ProjectPaths.SafePath(Settings.DropPath, name.Replace('\\', '/')));
            foreach (var monster in world.MonsterInfoList)
            {
                var name = (string.IsNullOrWhiteSpace(monster.DropPath) ? monster.Name : monster.DropPath) + ".txt";
                if (!File.Exists(Path.Combine(Settings.DropPath, name))) { missingDrops.Add(monster.Index); continue; }
                try { monster.Drops = DropInfo.Parse(ReadDrop(name), monster.Name, read: ReadDrop); }
                catch (Exception error) { dropErrors.Add(monster.Index + ":" + error.Message); }
            }
            IEnumerable<object> Drops(IEnumerable<DropInfo> drops, decimal chance = 1, bool quest = false, int depth = 0) => depth > 16 ? [] : drops.Where(drop => drop.BaseProbability > 0)
                .SelectMany(drop => drop.GroupedDrop != null ? Drops(drop.GroupedDrop, chance * drop.BaseProbability, quest || drop.QuestRequired, depth + 1) :
                    new object[] { new { Item = drop.Item?.Index ?? 0, Gold = drop.Gold, drop.Count, Probability = chance * drop.BaseProbability, QuestOnly = quest || drop.QuestRequired } });
            var npcs = world.NPCInfoList.Select(npc =>
            {
                var path = ProjectPaths.SafePath(Path.Combine(paths.World, "Envir/NPCs"), npc.FileName.Replace('\\', '/') + ".txt");
                var lines = File.Exists(path) ? File.ReadAllLines(path).Select(line => line.Trim()).ToArray() : [];
                var at = Array.FindIndex(lines, line => line.StartsWith("[QUESTS]", StringComparison.OrdinalIgnoreCase));
                var quests = at < 0 ? [] : lines.Skip(at + 1).TakeWhile(line => !line.StartsWith('[')).Select(line => int.TryParse(line, out var id) ? id : 0).Where(id => id != 0).ToArray();
                var moves = lines.Where(line => Regex.IsMatch(line, @"^(MOVE|MAPMOVE|GROUPMOVE|INSTANCEMOVE|CITYTRAVEL)\s", RegexOptions.IgnoreCase)).ToArray();
                return new { npc.Index, npc.Name, npc.FileName, npc.MapIndex, X = npc.Location.X, Y = npc.Location.Y, Exists = File.Exists(path), Quests = quests, ScriptMoves = moves };
            }).ToArray();
            var publicMaps = CompanionPlanning.Routes(world.MapInfoList.First(map => map.SafeZones.Any(zone => zone.StartPoint)).Index, world.MapInfoList).Keys.ToHashSet();
            var serviceMaps = new HashSet<int>(publicMaps);
            while (true)
            {
                var count = serviceMaps.Count;
                foreach (var npc in npcs.Where(npc => serviceMaps.Contains(npc.MapIndex) && npc.FileName.StartsWith("CityTravel/", StringComparison.Ordinal)))
                foreach (var line in npc.ScriptMoves)
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 6 && parts[0] == "CITYTRAVEL" && int.TryParse(parts[1], out var id) && world.MapInfoList.Any(map => map.Index == id))
                        serviceMaps.UnionWith(CompanionPlanning.Routes(id, world.MapInfoList).Keys);
                }
                if (count == serviceMaps.Count) break;
            }
            string Hash(Action<BinaryWriter> save)
            { using var buffer = new MemoryStream(); using (var writer = new BinaryWriter(buffer, System.Text.Encoding.UTF8, true)) save(writer); return Convert.ToHexString(SHA256.HashData(buffer.ToArray())); }
            var destinations = new Dictionary<(int Map, int Exit), object>();
            var geometryErrors = new List<string>();
            var maps = world.MapInfoList.Select(info =>
            {
                var map = new Map(new MapInfo { FileName = info.FileName }); var loaded = map.Load();
                if (!loaded) geometryErrors.Add(info.Index + ":" + info.FileName);
                bool Walk(System.Drawing.Point point) => loaded && map.ValidPoint(point);
                object? Nearest(System.Drawing.Point point, int radius = 8)
                {
                    for (var distance = 0; distance <= radius; distance++)
                    for (var y = point.Y - distance; y <= point.Y + distance; y++)
                    for (var x = point.X - distance; x <= point.X + distance; x++)
                        if (Math.Max(Math.Abs(x - point.X), Math.Abs(y - point.Y)) == distance && Walk(new(x, y))) return new { X = x, Y = y };
                    return null;
                }
                foreach (var source in world.MapInfoList)
                for (var i = 0; i < source.Movements.Count; i++)
                {
                    var movement = source.Movements[i];
                    if (movement.MapIndex == info.Index) destinations[(source.Index, i)] = new { Walkable = Walk(movement.Destination), Nearest = Nearest(movement.Destination) };
                }
                var mask = new byte[(map.Width * map.Height + 7) / 8];
                if (loaded) foreach (var point in map.WalkableCells ?? []) { var bit = point.Y * map.Width + point.X; mask[bit / 8] |= (byte)(1 << bit % 8); }
                var spawns = info.Respawns.Select(spawn => new { spawn.RespawnIndex, spawn.MonsterIndex, spawn.Count, X = spawn.Location.X, Y = spawn.Location.Y,
                    spawn.Spread, spawn.Delay, spawn.RandomDelay, Nearest = Nearest(spawn.Location), ValidCells = loaded ? map.GetRespawnCells(spawn).Count : 0 }).ToArray();
                var exits = info.Movements.Select((exit, position) => new { Position = position, Data = new { exit.MapIndex, X = exit.Source.X, Y = exit.Source.Y, ToX = exit.Destination.X, ToY = exit.Destination.Y,
                    exit.NeedHole, exit.NeedMove, exit.ConquestIndex, SourceWalkable = Walk(exit.Source), Nearest = Nearest(exit.Source) } }).ToArray();
                return new { info.Index, Hash = Hash(info.Save), info.FileName, info.Title, Mask = Convert.ToBase64String(mask), Loaded = loaded, map.Width, map.Height, Walkable = map.WalkableCells?.Count ?? 0,
                    info.NoFight, info.NoDropMonster, info.NoExperience, info.NoEscape, info.NoReconnect, info.NeedHole, info.GT, info.RequiredGroup, info.RequiredGroupSize,
                    PublicWalkRoute = publicMaps.Contains(info.Index), PublicServiceRoute = serviceMaps.Contains(info.Index), Spawns = spawns, Exits = exits, Start = info.SafeZones.Any(zone => zone.StartPoint),
                    Npcs = npcs.Where(npc => npc.MapIndex == info.Index).Select(npc => npc.Index) };
            }).ToArray();
            var catalog = new
            {
                Version = paths.VersionName, DefinitionErrors = definitionErrors, MissingDropFiles = missingDrops, WorldHash = Convert.ToHexString(SHA256.HashData(snapshots["Server.MirDB"])), GeometryErrors = geometryErrors, DropErrors = dropErrors,
                Maps = maps.Select(map => new { map.Index, map.Hash, map.FileName, map.Title, map.Mask, map.Loaded, map.Width, map.Height, map.Walkable, map.NoFight, map.NoDropMonster, map.NoExperience, map.NoEscape, map.NoReconnect, map.NeedHole, map.GT, map.RequiredGroup, map.RequiredGroupSize, map.PublicWalkRoute, map.PublicServiceRoute, map.Spawns, Exits = map.Exits.Select(exit => new { exit.Position, Movement = exit.Data, Destination = destinations.GetValueOrDefault((map.Index, exit.Position)) }), map.Start, map.Npcs }), Npcs = npcs,
                Monsters = world.MonsterInfoList.Select(monster => new { monster.Index, monster.Name, monster.GameName, monster.Level, monster.AI, Image = monster.Image.ToString(), monster.IsBoss,
                    HP = monster.Stats[Stat.HP], monster.Experience, monster.DropPath, Drops = Drops(monster.Drops).ToArray() }),
                Quests = world.QuestInfoList.Select(quest => new { quest.Index, Hash = Hash(quest.Save), quest.Name, quest.Group, quest.FileName, Type = quest.Type.ToString(), quest.RequiredQuest,
                    quest.RequiredMinLevel, quest.RequiredMaxLevel, Class = (byte)quest.RequiredClass, quest.ExpReward, quest.GoldReward,
                    Accept = npcs.Where(npc => npc.Quests.Contains(quest.Index)).Select(npc => npc.Index), Finish = npcs.Where(npc => npc.Quests.Contains(-quest.Index)).Select(npc => npc.Index),
                    Kills = quest.KillTasks.Select(task => new { Monster = task.Monster.Index, task.Monster.Name, task.Count }),
                    Collect = quest.ItemTasks.Select(task => new { Item = task.Item.Index, task.Count }), Carry = quest.CarryItems.Select(task => new { Item = task.Item.Index, task.Count }),
                    FixedRewards = quest.FixedRewards.Select(task => new { Item = task.Item.Index, task.Count }), SelectRewards = quest.SelectRewards.Select(task => new { Item = task.Item.Index, task.Count }),
                    Flags = quest.FlagTasks.Select(task => task.Number), quest.Description, quest.TaskDescription }),
                Equipment = world.ItemInfoList.Where(item => item.IsEquipment).Select(item => new { item.Index, item.Name, item.FriendlyName, Type = item.Type.ToString(), item.Image, item.Shape,
                    RequiredClass = item.RequiredClass.ToString(), Purpose = EquipmentRoles.AutomationClass(item).ToString(), item.RequiredType, item.RequiredAmount, Grade = item.Grade.ToString(),
                    Stats = item.Stats.Values.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value), Set = item.Set.ToString() }),
                Sets = world.EquipmentSets.Sets, Experience = Settings.ExperienceList.Take(70).ToArray()
            };
            File.WriteAllText(output, JsonSerializer.Serialize(catalog, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            Console.WriteLine($"PASS read-only gameplay audit: {maps.Length} maps, {world.MonsterInfoList.Count} monsters, {world.QuestInfoList.Count} quests, {geometryErrors.Count} missing maps, {dropErrors.Count} drop failures.");
        }
        finally { DatabaseStorage.Current = before; Directory.SetCurrentDirectory(cwd); }
    }
    private sealed class ReadOnly(Dictionary<string, byte[]> values) : DatabaseStorage
    {
        private static string Key(string name) => name.Replace('\\', '/').TrimStart('.', '/');
        public override bool Contains(string name) => values.ContainsKey(Key(name));
        public override Stream Read(string name) => new MemoryStream(values[Key(name)], false);
        public override void Write(string name, byte[] data) => throw new InvalidOperationException("玩法审计只读。");
        public override void Remove(string name) => throw new InvalidOperationException("玩法审计只读。");
        public override string[] List(string directory, string pattern) => [];
    }
}
