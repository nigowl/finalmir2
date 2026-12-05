using System.Drawing;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mir2.Hosting;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.ConsoleHost;

// 只安装已审阅清单，日常开服不会猜测或重写自定义玩法。
public static class GameplayWorldRevision
{
    public sealed record SpawnFix(int Id, int X, int Y, int Monster = 0, ushort Count = 0, ushort Spread = 0, ushort Delay = 0);
    public sealed record ExitFix(int Position, int? X = null, int? Y = null, int? ToX = null, int? ToY = null, bool Remove = false);
    public sealed record MapFix(int Id, string File, string Before, string After, SpawnFix[] Spawns, ExitFix[] Exits);
    public sealed record QuestFix(int Id, string Before, string After, int Min, int Max, int Previous, RequiredClass Class);
    public sealed record ScriptFix(string File, string Before, string After, string Text);
    public sealed record Plan(MapFix[] Maps, QuestFix[] Quests, ScriptFix[] Scripts);
    public sealed record Result(int Maps, int Spawns, int Exits, int Quests, int Scripts, string Backup);

    public static byte[] Bytes(Action<BinaryWriter> save)
    { using var stream = new MemoryStream(); using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) save(writer); return stream.ToArray(); }
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    public static Plan ReadPlan()
    {
        using var stream = typeof(GameplayWorldRevision).Assembly.GetManifestResourceStream("Mir2.Server.GameplayWorldRevision.json") ?? throw new InvalidDataException("缺少玩法修订清单。");
        return JsonSerializer.Deserialize<Plan>(stream) ?? throw new InvalidDataException("玩法修订清单为空。");
    }
    public static void Change(MapInfo map, MapFix fix)
    {
        foreach (var spawn in fix.Spawns)
        {
            if (spawn.Monster > 0)
            {
                if (map.Respawns.Any(old => old.RespawnIndex == spawn.Id)) throw new InvalidDataException("新增刷新编号重复。");
                map.Respawns.Add(new() { RespawnIndex = spawn.Id, MonsterIndex = spawn.Monster, Location = new(spawn.X, spawn.Y), Count = spawn.Count, Spread = spawn.Spread, Delay = spawn.Delay });
            }
            else (map.Respawns.Single(old => old.RespawnIndex == spawn.Id)).Location = new(spawn.X, spawn.Y);
        }
        foreach (var exit in fix.Exits.OrderByDescending(exit => exit.Position))
        {
            var movement = map.Movements[exit.Position];
            if (exit.Remove) { map.Movements.RemoveAt(exit.Position); continue; }
            if (exit.X.HasValue != exit.Y.HasValue || exit.ToX.HasValue != exit.ToY.HasValue) throw new InvalidDataException("出入口坐标不完整。");
            if (exit.X.HasValue) movement.Source = new(exit.X.Value, exit.Y!.Value);
            if (exit.ToX.HasValue) movement.Destination = new(exit.ToX.Value, exit.ToY!.Value);
        }
    }
    public static void Change(QuestInfo quest, QuestFix fix)
    { quest.RequiredMinLevel = fix.Min; quest.RequiredMaxLevel = fix.Max; quest.RequiredQuest = fix.Previous; quest.RequiredClass = fix.Class; }

    public static Result Apply(ProjectPaths paths, SqliteDatabaseStorage storage, bool checkOnly)
    {
        Settings.MapPath = Path.Combine(paths.Assets, "maps");
        var world = Envir.Main;
        if (world.Running || !world.LoadDB()) throw new InvalidOperationException("请先正常保存并停止所选版本。");
        using var source = storage.Read(Envir.DatabasePath); using var buffer = new MemoryStream(); source.CopyTo(buffer); var original = buffer.ToArray();
        if (BitConverter.ToInt32(original, 0) != Envir.Version || BitConverter.ToInt32(original, 4) != Envir.CustomVersion) throw new InvalidDataException("世界格式未核对，整批取消。");
        var plan = ReadPlan(); var revised = original; var maps = 0; var quests = 0; var spawns = 0; var exits = 0;
        var files = new Dictionary<string, byte[]>();
        foreach (var fix in plan.Maps)
        {
            var map = world.MapInfoList.Single(map => map.Index == fix.Id && map.FileName == fix.File);
            var before = Bytes(map.Save); var hash = Hash(before);
            if (hash == fix.After) continue;
            if (hash != fix.Before) throw new InvalidDataException($"地图 #{fix.Id} 已自定义或来自其他版本，整批取消。");
            using var reader = new BinaryReader(new MemoryStream(before)); var copy = new MapInfo(reader); Change(copy, fix); var after = Bytes(copy.Save);
            if (Hash(after) != fix.After) throw new InvalidDataException("地图目标指纹不符。");
            var terrain = new Map(new MapInfo { FileName = copy.FileName }); if (!terrain.Load()) throw new InvalidDataException("地图地形缺失。");
            foreach (var spawn in fix.Spawns)
            {
                var actual = copy.Respawns.Single(spawnInfo => spawnInfo.RespawnIndex == spawn.Id);
                if (world.GetMonsterInfo(actual.MonsterIndex) == null || terrain.GetRespawnCells(actual).Count == 0) throw new InvalidDataException("刷新区无有效怪物或格子。");
            }
            foreach (var exit in fix.Exits.Where(exit => !exit.Remove))
            {
                var position = exit.Position - fix.Exits.Count(removed => removed.Remove && removed.Position < exit.Position);
                var actual = copy.Movements[position];
                if (!terrain.ValidPoint(actual.Source)) throw new InvalidDataException("出图格不可行走。");
                var target = world.MapInfoList.Single(mapInfo => mapInfo.Index == actual.MapIndex);
                var targetTerrain = new Map(new MapInfo { FileName = target.FileName });
                if (!targetTerrain.Load() || !targetTerrain.ValidPoint(actual.Destination)) throw new InvalidDataException("入图格不可行走。");
            }
            revised = ClassicEquipmentRevision.ReplaceItemBlock(revised, before, after); maps++; spawns += fix.Spawns.Length; exits += fix.Exits.Length;
        }
        var newSpawns = plan.Maps.SelectMany(map => map.Spawns).Where(spawn => spawn.Monster > 0).ToArray();
        if (newSpawns.Length != newSpawns.Select(spawn => spawn.Id).Distinct().Count()) throw new InvalidDataException("新增刷新编号重复。");
        foreach (var spawn in newSpawns)
            if (world.MapInfoList.Where(map => !plan.Maps.Any(fix => fix.Id == map.Index && fix.Spawns.Any(fixSpawn => fixSpawn.Monster > 0 && fixSpawn.Id == spawn.Id)))
                .SelectMany(map => map.Respawns).Any(existing => existing.RespawnIndex == spawn.Id)) throw new InvalidDataException("新增刷新编号被其他地图占用。");
        var next = newSpawns.Select(spawn => spawn.Id).DefaultIfEmpty(0).Max();
        if (next > BitConverter.ToInt32(revised, 36)) BitConverter.GetBytes(next).CopyTo(revised, 36);
        foreach (var fix in plan.Quests)
        {
            var quest = world.QuestInfoList.Single(quest => quest.Index == fix.Id); var before = Bytes(quest.Save); var hash = Hash(before);
            if (hash == fix.After) continue;
            if (hash != fix.Before) throw new InvalidDataException($"任务 #{fix.Id} 已自定义，整批取消。");
            using var reader = new BinaryReader(new MemoryStream(before)); var copy = new QuestInfo(reader); Change(copy, fix); var after = Bytes(copy.Save);
            if (Hash(after) != fix.After) throw new InvalidDataException("任务目标指纹不符。");
            revised = ClassicEquipmentRevision.ReplaceItemBlock(revised, before, after); quests++;
        }
        foreach (var fix in plan.Scripts)
        {
            var file = ProjectPaths.SafePath(paths.World, fix.File); var current = File.ReadAllBytes(file); var after = Encoding.UTF8.GetBytes(fix.Text);
            if (Hash(after) != fix.After) throw new InvalidDataException("脚本目标指纹不符。");
            if (Hash(current) == fix.After) continue;
            if (Hash(current) != fix.Before) throw new InvalidDataException("脚本已自定义，整批取消：" + fix.File);
            files.Add(file, after);
        }
        var result = new Result(maps, spawns, exits, quests, files.Count, "");
        if (checkOnly || revised.SequenceEqual(original) && files.Count == 0) return result;
        var backup = ChineseWorldTranslation.Backup(paths, storage, "gameplay-world");
        ChineseWorldTranslation.Replace(Path.Combine(backup, "gameplay-plan.json"), JsonSerializer.SerializeToUtf8Bytes(plan));
        var written = new List<string>();
        try
        {
            foreach (var (file, content) in files) { ChineseWorldTranslation.Replace(file, content); written.Add(file); }
            storage.Transaction(() => storage.Write(Envir.DatabasePath, revised));
        }
        catch
        {
            foreach (var file in written) ChineseWorldTranslation.Replace(file, File.ReadAllBytes(Path.Combine(backup, "world", Path.GetRelativePath(paths.World, file))));
            throw;
        }
        return result with { Backup = backup };
    }
}
