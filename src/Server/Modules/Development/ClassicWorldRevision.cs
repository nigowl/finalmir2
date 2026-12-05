using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mir2.Hosting;
using Server.Helpers;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.ConsoleHost;

public sealed record ClassicWorldResult(int Items, int Maps, int Sets, int Files, string Backup);

public static class ClassicWorldRevision
{
    private const string DropMarker = "; FinalMir2 classic equipment drops v1";
    public static ClassicWorldResult Apply(ProjectPaths paths, SqliteDatabaseStorage storage, bool checkOnly)
    {
        var world = Envir.Main;
        if (world.Running || !world.LoadDB()) throw new InvalidOperationException("请先正常保存并停止所选版本。");
        using var input = storage.Read(Envir.DatabasePath); using var copy = new MemoryStream(); input.CopyTo(copy); var original = copy.ToArray();
        var plan = ClassicWorldEquipment.Build(world); var previousCatalog = world.EquipmentSets;
        world.ItemInfoList.AddRange(plan.Items);
        var additions = plan.Sets.Where(set => !previousCatalog.Sets.Any(old => old.Name == set.Name)).ToArray();
        var nextSet = previousCatalog.Sets.Select(set => set.Id).DefaultIfEmpty(0).Max();
        foreach (var set in additions) set.Id = checked(++nextSet);
        var catalog = new EquipmentSetCatalog { Sets = previousCatalog.Sets.Concat(additions).ToArray() };
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        string Current(string file) => files.GetValueOrDefault(file, File.Exists(file) ? File.ReadAllText(file) : "");
        void FilePlan(string file, string content)
        { if (!File.Exists(file) || File.ReadAllText(file) != content) files[file] = content; }
        string DropPath(string name) => ProjectPaths.SafePath(Path.Combine(paths.World, "Envir/Drops"), name.Replace('\\', '/'));
        string ReadDrop(string name)
        {
            var relative = name.Replace('\\', '/');
            if (relative.StartsWith("ClassicSets/", StringComparison.Ordinal)) return "";
            var file = DropPath(relative); return File.Exists(file) ? File.ReadAllText(file) : throw new FileNotFoundException("掉落引用不存在。", file);
        }
        try
        {
            EquipmentSetRules.Validate(catalog, world);
            var revised = PatchWorld(original, plan.Items, out var mapCount);
            var available = world.MapInfoList.Where(map => !map.NoFight && !map.NoDropMonster).SelectMany(map => map.Respawns)
                .Where(spawn => spawn.Count > 0).Select(spawn => spawn.MonsterIndex).ToHashSet();
            var sources = new Dictionary<int, HashSet<int>>();
            foreach (var monster in world.MonsterInfoList.Where(monster => available.Contains(monster.Index)))
            {
                var path = (monster.DropPath.Length == 0 ? monster.Name : monster.DropPath).Replace('\\', '/') + ".txt";
                if (!File.Exists(DropPath(path))) continue;
                foreach (var drop in Flatten(DropInfo.Parse(ReadDrop(path), monster.Name, read: ReadDrop)))
                {
                    if (!sources.TryGetValue(drop.Item.Index, out var ids)) sources[drop.Item.Index] = ids = [];
                    ids.Add(monster.Index);
                }
            }
            foreach (var (monsterId, rules) in plan.Drops)
            {
                var selected = rules.Where(pair => sources.GetValueOrDefault(pair.Key)?.Contains(monsterId) != true).OrderBy(pair => pair.Key).ToArray();
                if (selected.Length == 0) continue;
                var monster = world.GetMonsterInfo(monsterId); var name = "ClassicSets/" + monsterId + ".txt"; var target = DropPath(name);
                var text = DropMarker + "\n" + string.Concat(selected.Select(rule => $"1/{rule.Value} {world.GetItemInfo(rule.Key).Name} 1\n"));
                if (File.Exists(target) && File.ReadAllText(target) != text) throw new InvalidDataException("套装掉落文件已有其他内容，未覆盖：" + name);
                var parsed = DropInfo.Parse(text, monster.Name);
                if (parsed.Count != selected.Length || parsed.Any(drop => drop.Item == null || drop.Count != 1 || drop.QuestRequired)) throw new InvalidDataException("套装掉落未通过原解析器校验。");
                FilePlan(target, text);
                var root = DropPath((monster.DropPath.Length == 0 ? monster.Name : monster.DropPath).Replace('\\', '/') + ".txt");
                if (File.ReadAllText(root).StartsWith("; FinalMir2 companion fragments v1\n", StringComparison.Ordinal))
                {
                    var insert = Regex.Match(File.ReadAllText(root), @"(?m)^#INSERT \[([^\r\n]+\.txt)\]$");
                    if (!insert.Success) throw new InvalidDataException("碎片外层表缺少原掉落引用。");
                    root = DropPath(insert.Groups[1].Value);
                }
                var before = Current(root); var reference = "#INSERT [" + name + "]";
                if (!before.Replace("\r\n", "\n").Split('\n').Contains(reference)) FilePlan(root, before.TrimEnd() + "\n" + reference + "\n");
            }
            var translations = ChineseWorldText.Load();
            foreach (var folder in new[] { "Envir/NPCs", "Envir/SystemScripts" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(paths.World, folder), "*.txt", SearchOption.AllDirectories))
            {
                var before = File.ReadAllText(file); var text = ClassicWorldCopy.Rewrite(before, translations);
                if (Path.GetRelativePath(paths.World, file).Replace('\\', '/').StartsWith("Envir/NPCs/CityTravel/", StringComparison.Ordinal)) text = ClassicWorldCopy.TravelGuide(text, catalog);
                FilePlan(file, text);
            }
            var notice = Path.Combine(paths.World, "Envir/Notice.txt"); FilePlan(notice, ClassicWorldCopy.Notice(File.ReadAllText(notice)));
            var result = new ClassicWorldResult(plan.Items.Count, mapCount, additions.Length, files.Count, "");
            if (checkOnly || plan.Items.Count + mapCount + additions.Length + files.Count == 0) return result;
            var backup = ChineseWorldTranslation.Backup(paths, storage, "classic-world"); var written = new List<string>();
            try
            {
                foreach (var (file, text) in files) { AssetCatalog.AtomicText(file, text); written.Add(file); }
                storage.Transaction(() =>
                {
                    storage.Write(Envir.DatabasePath, revised);
                    storage.Write(EquipmentSetRules.Snapshot, JsonSerializer.SerializeToUtf8Bytes(catalog));
                });
            }
            catch
            {
                foreach (var file in written)
                {
                    var before = Path.Combine(backup, "world", Path.GetRelativePath(paths.World, file));
                    if (File.Exists(before)) ChineseWorldTranslation.Replace(file, File.ReadAllBytes(before)); else File.Delete(file);
                }
                throw;
            }
            return result with { Backup = backup };
        }
        finally
        {
            foreach (var item in plan.Items) world.ItemInfoList.Remove(item);
            world.EquipmentSets = previousCatalog;
            EquipmentCatalog.Refresh(world.ItemInfoList, previousCatalog, world.PublicShopCatalog);
        }
    }

    private static IEnumerable<DropInfo> Flatten(IEnumerable<DropInfo> drops)
    {
        foreach (var drop in drops.Where(drop => drop.BaseProbability > 0 && !drop.QuestRequired))
            if (drop.GroupedDrop != null) { foreach (var child in Flatten(drop.GroupedDrop)) yield return child; }
            else if (drop.Item != null) yield return drop;
    }

    // 只替换标题字串、追加物品与物品计数器，其余世界字节逐字保留。
    public static byte[] PatchWorld(byte[] original, List<ItemInfo> additions, out int mapCount)
    {
        using var stream = new MemoryStream(original); using var reader = new BinaryReader(stream);
        var version = reader.ReadInt32(); var custom = reader.ReadInt32();
        if (version != Envir.Version || custom != Envir.CustomVersion) throw new InvalidDataException("世界格式尚未核对，未安装套装和地图。");
        stream.Position = 40; var count = reader.ReadInt32();
        var edits = new List<(int Start, int End, byte[] Data)>(); mapCount = 0;
        byte[] Encode(Action<BinaryWriter> write)
        { using var bytes = new MemoryStream(); using (var writer = new BinaryWriter(bytes, Encoding.UTF8, true)) write(writer); return bytes.ToArray(); }
        for (var i = 0; i < count; i++)
        {
            var start = stream.Position; reader.ReadInt32(); reader.ReadString(); var titleStart = (int)stream.Position; reader.ReadString(); var titleEnd = (int)stream.Position;
            stream.Position = start; var map = new MapInfo(reader); var title = ClassicWorldMaps.Title(map);
            if (title == map.Title) continue;
            edits.Add((titleStart, titleEnd, Encode(writer => writer.Write(title)))); mapCount++;
        }
        var itemStart = (int)stream.Position; var items = reader.ReadInt32(); var recordsStart = (int)stream.Position; var ids = new HashSet<int>();
        for (var i = 0; i < items; i++) ids.Add(new ItemInfo(reader, version, custom).Index);
        var itemEnd = (int)stream.Position;
        if (additions.Count > 0)
        {
            if (additions.Any(item => item.Index <= BitConverter.ToInt32(original, 12) || !ids.Add(item.Index))) throw new InvalidDataException("新增物品编号冲突。");
            edits.Add((12, 16, BitConverter.GetBytes(additions.Max(item => item.Index))));
            edits.Add((itemStart, itemEnd, Encode(writer => { writer.Write(items + additions.Count); writer.Write(original.AsSpan(recordsStart, itemEnd - recordsStart)); foreach (var item in additions) item.Save(writer); })));
        }
        using var output = new MemoryStream(); var cursor = 0;
        foreach (var edit in edits.OrderBy(edit => edit.Start))
        { if (edit.Start < cursor) throw new InvalidDataException("世界修订范围重叠。"); output.Write(original.AsSpan(cursor, edit.Start - cursor)); output.Write(edit.Data); cursor = edit.End; }
        output.Write(original.AsSpan(cursor)); return output.ToArray();
    }
}
