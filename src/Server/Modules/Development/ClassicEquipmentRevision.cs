using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mir2.Hosting;
using Server.MirEnvir;

namespace Server.ConsoleHost;

// 仅由显式离线命令安装一次；日常开服不覆盖管理员后续调整。
public static class ClassicEquipmentRevision
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    public static EquipmentRevision[] ReadPlan(bool armourGenders = false)
    {
        var name = armourGenders ? "ArmourGenderRevision" : "ClassicEquipmentRevision";
        using var stream = typeof(ClassicEquipmentRevision).Assembly.GetManifestResourceStream($"Mir2.Server.{name}.json")
            ?? throw new InvalidDataException("缺少装备修正清单。");
        return JsonSerializer.Deserialize<EquipmentRevision[]>(stream, Json) ?? throw new InvalidDataException("装备修正清单为空。");
    }

    public static string Apply(ProjectPaths paths, SqliteDatabaseStorage storage, bool checkOnly = false, bool armourGenders = false)
    {
        var world = Envir.Main;
        if (world.Running || !storage.Contains(Envir.DatabasePath)) throw new InvalidOperationException("请先正常保存并停止所选版本，再修正装备。");
        if (!world.LoadDB()) throw new InvalidDataException("无法读取世界定义，未修正装备。");
        using var originalStream = storage.Read(Envir.DatabasePath);
        using var originalBytes = new MemoryStream(); originalStream.CopyTo(originalBytes);
        var original = originalBytes.ToArray(); var beforeItems = ItemBlock(world.ItemInfoList);
        var plan = ReadPlan(armourGenders);
        var changes = Prepare(world.ItemInfoList, plan);
        var summary = $"装备修正预检通过：{plan.Length} 项受版本校验保护，{changes.Count} 项待更新。";
        _ = ReplaceItemBlock(original, beforeItems, beforeItems);
        if (checkOnly || changes.Count == 0) return summary;
        try
        {
            foreach (var change in changes) Copy(change.After, change.Target);
            // 原离线整库重存会规范化其他世界字段；只替换由原ItemInfo序列化确认的唯一物品段。
            var revised = ReplaceItemBlock(original, beforeItems, ItemBlock(world.ItemInfoList));
            var backup = ChineseWorldTranslation.Backup(paths, storage, armourGenders ? "armour-genders" : "classic-equipment");
            ChineseWorldTranslation.Replace(Path.Combine(backup, "equipment-revision.json"), JsonSerializer.SerializeToUtf8Bytes(plan, Json));
            storage.Transaction(() => storage.Write(Envir.DatabasePath, revised));
            return summary + " 已提交；完整数据库及世界备份：" + backup;
        }
        catch
        {
            foreach (var change in changes) Copy(change.Before, change.Target);
            EquipmentCatalog.Refresh(world.ItemInfoList, world.EquipmentSets, world.PublicShopCatalog);
            throw;
        }
    }

    private static byte[] ItemBlock(List<ItemInfo> items)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
        { writer.Write(items.Count); foreach (var item in items) item.Save(writer); }
        return stream.ToArray();
    }

    public static byte[] ReplaceItemBlock(byte[] original, byte[] before, byte[] after)
    {
        var offset = before.Length == 0 ? -1 : original.AsSpan().IndexOf(before);
        if (offset < 0 || original.AsSpan(offset + 1).IndexOf(before) >= 0)
            throw new InvalidDataException("世界物品段无法唯一确认，格式可能不同，未写入任何修改。");
        using var stream = new MemoryStream();
        stream.Write(original.AsSpan(0, offset)); stream.Write(after); stream.Write(original.AsSpan(offset + before.Length));
        return stream.ToArray();
    }

    public static List<(ItemInfo Target, ItemInfo Before, ItemInfo After)> Prepare(IEnumerable<ItemInfo> source, EquipmentRevision[] plan)
    {
        if (plan.Length == 0 || plan.Select(p => p.Id).Distinct().Count() != plan.Length) throw new InvalidDataException("装备修正清单为空或编号重复。");
        var items = source.ToDictionary(item => item.Index);
        var changes = new List<(ItemInfo, ItemInfo, ItemInfo)>();
        foreach (var patch in plan)
        {
            if (!items.TryGetValue(patch.Id, out var item) || !item.IsEquipment || item.Name != patch.Name)
                throw new InvalidDataException($"装备 #{patch.Id} 身份不符，整批取消。");
            var hash = Hash(item);
            if (hash == patch.After) continue;
            if (hash != patch.Before) throw new InvalidOperationException($"装备 #{patch.Id} {item.FriendlyName} 已被修改或来自其他版本，整批取消。");
            var before = Clone(item); var after = Clone(item);
            patch.ApplyTo(after);
            if (Hash(after) != patch.After) throw new InvalidDataException($"装备 #{patch.Id} 修正目标校验失败，整批取消。");
            changes.Add((item, before, after));
        }
        return changes;
    }

    public static string Hash(ItemInfo item)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) item.Save(writer);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }

    private static ItemInfo Clone(ItemInfo item)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) item.Save(writer);
        stream.Position = 0;
        using var reader = new BinaryReader(stream);
        return new ItemInfo(reader);
    }

    private static void Copy(ItemInfo from, ItemInfo to)
    {
        to.Stats = new Stats(from.Stats); to.RequiredType = from.RequiredType; to.RequiredAmount = from.RequiredAmount;
        to.Weight = from.Weight; to.Durability = from.Durability; to.ClassBased = from.ClassBased; to.RequiredClass = from.RequiredClass;
        to.RequiredGender = from.RequiredGender;
    }
}

public sealed record EquipmentRevision
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Before { get; init; } = "";
    public string After { get; init; } = "";
    public string Basis { get; init; } = "";
    public Dictionary<Stat, int> Stats { get; init; } = [];
    public RequiredType? RequiredType { get; init; }
    public RequiredClass? RequiredClass { get; init; }
    public RequiredGender? RequiredGender { get; init; }
    public byte? RequiredAmount { get; init; }
    public byte? Weight { get; init; }
    public ushort? Durability { get; init; }
    public bool? ClassBased { get; init; }

    public void ApplyTo(ItemInfo item)
    {
        if (Stats.Any(pair => !Enum.IsDefined(pair.Key) || Math.Abs((long)pair.Value) > 1000000) ||
            RequiredType.HasValue && !Enum.IsDefined(RequiredType.Value) ||
            RequiredClass.HasValue && ((int)RequiredClass.Value < 1 || (int)RequiredClass.Value > 31) ||
            RequiredGender.HasValue && ((int)RequiredGender.Value < 1 || (int)RequiredGender.Value > 3)) throw new InvalidDataException("装备修正属性无效。");
        item.Stats = new Stats();
        foreach (var (stat, value) in Stats) item.Stats[stat] = value;
        if (RequiredType.HasValue) item.RequiredType = RequiredType.Value;
        if (RequiredClass.HasValue) item.RequiredClass = RequiredClass.Value;
        if (RequiredGender.HasValue) item.RequiredGender = RequiredGender.Value;
        if (RequiredAmount.HasValue) item.RequiredAmount = RequiredAmount.Value;
        if (Weight.HasValue) item.Weight = Weight.Value;
        if (Durability.HasValue) item.Durability = Durability.Value;
        if (ClassBased.HasValue) item.ClassBased = ClassBased.Value;
    }
}
