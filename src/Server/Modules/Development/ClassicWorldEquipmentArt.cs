using System.Text.Json;
using System.Text.Json.Serialization;
using Mir2.Hosting;
using Server.Helpers;
using Server.MirEnvir;

namespace Server.ConsoleHost;

public sealed record EquipmentArtRevision(int Id, string Name, string Before, string After, ushort Image, short Shape, string Basis);
public sealed record EquipmentArtResult(int Items, int Sets, int Files, string Backup);

// 显式离线迁移：旧7件配置不能先交给新的4/6件加载器，也不能整库重存已有资产。
public static class ClassicWorldEquipmentArt
{
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private static readonly Lazy<EquipmentArtRevision[]> Plan = new(() =>
    {
        using var stream = typeof(ClassicWorldEquipmentArt).Assembly.GetManifestResourceStream("Mir2.Server.ClassicWorldEquipmentArt.json")
            ?? throw new InvalidDataException("缺少装备素材修订清单。");
        return JsonSerializer.Deserialize<EquipmentArtRevision[]>(stream, Json) ?? throw new InvalidDataException("装备素材修订清单为空。");
    });
    public static EquipmentArtRevision[] ReadPlan() => Plan.Value;
    public static void ApplyToNew(ItemInfo item)
    {
        if (Plan.Value.SingleOrDefault(patch => patch.Name == item.Name) is not { } patch) return;
        item.Image = patch.Image; item.Shape = patch.Shape;
    }
    public static string TargetHash(ItemInfo item)
    {
        var image = item.Image; var shape = item.Shape;
        try { ApplyToNew(item); return ClassicEquipmentRevision.Hash(item); }
        finally { item.Image = image; item.Shape = shape; }
    }
    public static EquipmentSetCatalog Accessories(EquipmentSetCatalog source, Envir world)
    {
        if (source?.Schema != 1 || source.Sets == null || source.Sets.Any(set => set?.Items == null || set.Bonuses == null || set.Bonuses.Any(bonus => bonus == null || bonus.Pieces is not (4 or 6 or 7))))
            throw new InvalidDataException("旧套装格式未知，原数据已保留。");
        foreach (var set in source.Sets)
        {
            if (set.Bonuses.Select(b => b.Pieces).Distinct().Count() != set.Bonuses.Length || set.Bonuses.Length > 3 ||
                set.Items.Any(id => world.GetItemInfo(id) is not { } item || !EquipmentSets.Supports(item) && (item.Type != ItemType.Weapon || item.IsFishingRod)))
                throw new InvalidDataException("旧套装成员或档位无效，原配置已保留。");
            foreach (var bonus in set.Bonuses.Where(b => b.Pieces == 7))
            {
                if (!set.Items.Any(id => world.GetItemInfo(id).Type == ItemType.Weapon)) throw new InvalidDataException("旧7件套缺少武器，未转换。");
                EquipmentSetRules.Validate(new() { Sets = [set with { Items = set.Items.Where(id => EquipmentSets.Supports(world.GetItemInfo(id))).ToArray(), Bonuses = [bonus with { Pieces = 6 }] }] }, world);
            }
        }
        var catalog = source with { Sets = source.Sets.Select(set => set with {
            Items = set.Items.Where(id => world.GetItemInfo(id)?.Type is not (ItemType.Weapon or ItemType.Armour)).ToArray(),
            Bonuses = set.Bonuses.Where(bonus => bonus.Pieces != 7).ToArray()
        }).ToArray() };
        if (catalog.Sets.Any(set => set.Bonuses.Length == 0)) throw new InvalidDataException("存在只有7件奖励的自定义套装，请先明确其4/6件奖励，未丢弃原配置。");
        EquipmentSetRules.Validate(catalog, world); return catalog;
    }
    public static EquipmentArtResult Apply(ProjectPaths paths, SqliteDatabaseStorage storage, bool checkOnly)
    {
        var world = Envir.Main;
        if (world.Running || !storage.Contains(Envir.DatabasePath)) throw new InvalidOperationException("请先正常保存并停止所选版本。");
        var previousStorage = DatabaseStorage.Current;
        try
        {
            DatabaseStorage.Current = new Definitions(storage);
            if (!world.LoadDB()) throw new InvalidDataException("无法读取世界定义。");
        }
        finally { DatabaseStorage.Current = previousStorage; }
        var catalog = new EquipmentSetCatalog();
        if (storage.Contains(EquipmentSetRules.Snapshot))
        {
            using var stream = storage.Read(EquipmentSetRules.Snapshot);
            catalog = JsonSerializer.Deserialize<EquipmentSetCatalog>(stream, Json) ?? throw new InvalidDataException("无法读取旧套装。");
        }
        var revisedCatalog = Accessories(catalog, world);
        var sets = catalog.Sets.Zip(revisedCatalog.Sets).Count(pair => JsonSerializer.Serialize(pair.First) != JsonSerializer.Serialize(pair.Second));
        var plan = Plan.Value;
        if (plan.Length != 71 || plan.Select(patch => patch.Id).Distinct().Count() != plan.Length || plan.Select(patch => patch.Name).Distinct().Count() != plan.Length)
            throw new InvalidDataException("装备素材清单不完整或身份重复。");
        var changes = new List<(ItemInfo Item, ushort Image, short Shape)>();
        foreach (var patch in plan)
        {
            var item = world.GetItemInfo(patch.Id);
            if (item == null || item.Name != patch.Name || patch.Before.Length != 64 || patch.After.Length != 64)
                throw new InvalidDataException($"装备 #{patch.Id} 身份/指纹不符，整批取消。");
            var hash = ClassicEquipmentRevision.Hash(item);
            if (hash == patch.After) continue;
            if (hash != patch.Before || TargetHash(item) != patch.After) throw new InvalidDataException($"装备 #{patch.Id} 已自定义或版本不同，整批取消。");
            changes.Add((item, item.Image, item.Shape));
        }
        var files = new Dictionary<string, string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(paths.World, "Envir/NPCs/CityTravel"), "*.txt"))
        {
            var before = File.ReadAllText(file);
            if (!before.Contains("; FinalMir2 classic travel guide v1", StringComparison.Ordinal)) continue;
            var after = ClassicWorldCopy.TravelGuide(before, revisedCatalog); if (after != before) files.Add(file, after);
        }
        using var originalStream = storage.Read(Envir.DatabasePath); using var bytes = new MemoryStream(); originalStream.CopyTo(bytes);
        byte[] ItemBlock()
        {
            using var output = new MemoryStream(); using (var writer = new BinaryWriter(output, System.Text.Encoding.UTF8, true))
            { writer.Write(world.ItemInfoList.Count); foreach (var item in world.ItemInfoList) item.Save(writer); }
            return output.ToArray();
        }
        var beforeItems = ItemBlock(); var written = new List<string>(); var backup = "";
        try
        {
            foreach (var change in changes) ApplyToNew(change.Item);
            var revised = ClassicEquipmentRevision.ReplaceItemBlock(bytes.ToArray(), beforeItems, ItemBlock());
            var result = new EquipmentArtResult(changes.Count, sets, files.Count, "");
            if (checkOnly || changes.Count + sets + files.Count == 0) return result;
            backup = ChineseWorldTranslation.Backup(paths, storage, "equipment-art");
            foreach (var (file, text) in files) { AssetCatalog.AtomicText(file, text); written.Add(file); }
            storage.Transaction(() =>
            {
                if (changes.Count > 0) storage.Write(Envir.DatabasePath, revised);
                if (sets > 0) storage.Write(EquipmentSetRules.Snapshot, JsonSerializer.SerializeToUtf8Bytes(revisedCatalog));
            });
            return result with { Backup = backup };
        }
        catch
        {
            foreach (var file in written) ChineseWorldTranslation.Replace(file, File.ReadAllBytes(Path.Combine(backup, "world", Path.GetRelativePath(paths.World, file))));
            throw;
        }
        finally
        {
            foreach (var change in changes) { change.Item.Image = change.Image; change.Item.Shape = change.Shape; }
            world.EquipmentSets = catalog; EquipmentCatalog.Refresh(world.ItemInfoList, catalog, world.PublicShopCatalog);
        }
    }
    private sealed class Definitions(DatabaseStorage source) : DatabaseStorage
    {
        public override bool Contains(string name) => name.Replace('\\', '/').TrimStart('.', '/') != EquipmentSetRules.Snapshot && source.Contains(name);
        public override Stream Read(string name) => Contains(name) ? source.Read(name) : throw new FileNotFoundException(name);
        public override string[] List(string directory, string pattern) => source.List(directory, pattern);
        public override void Write(string name, byte[] data) => throw new InvalidOperationException("迁移预检只读。");
        public override void Remove(string name) => throw new InvalidOperationException("迁移预检只读。");
    }
}
