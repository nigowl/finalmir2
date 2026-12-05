using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Mir2.Hosting;
using Server.Helpers;
using Server.MirEnvir;

namespace Server.ConsoleHost;

public sealed record RetiredEquipment(int Id, string Name, string Before, string Basis, int Replacement = 0);
public sealed record EquipmentRetirementResult(int Definitions, int Assets, int Snapshots, int Files, string Backup);

// 仅按显式清单淘汰非经典重复品，不让日常开服反复清理或改变版本自定义。
public static class EquipmentRetirement
{
    public static RetiredEquipment[] ReadPlan()
    {
        using var stream = typeof(EquipmentRetirement).Assembly.GetManifestResourceStream("Mir2.Server.EquipmentRetirement.json")
            ?? throw new InvalidDataException("缺少装备淘汰清单。");
        return JsonSerializer.Deserialize<RetiredEquipment[]>(stream, new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })
            ?? throw new InvalidDataException("装备淘汰清单为空。");
    }
    public static EquipmentRetirementResult Apply(ProjectPaths paths, SqliteDatabaseStorage storage, bool checkOnly)
    {
        var world = Envir.Main;
        if (world.Running || !storage.Contains(Envir.DatabasePath) || !world.LoadDB()) throw new InvalidOperationException("请正常保存停服，并先完成4/6件套素材迁移。");
        var plan = ReadPlan();
        if (plan.Length != 173 || plan.Select(patch => patch.Id).Distinct().Count() != plan.Length) throw new InvalidDataException("淘汰清单不完整或重复。");
        var ids = plan.Select(patch => patch.Id).ToHashSet(); var selected = new List<ItemInfo>();
        foreach (var patch in plan)
        {
            var item = world.GetItemInfo(patch.Id);
            if (item == null) continue;
            if (item.Name != patch.Name || ClassicEquipmentRevision.Hash(item) != patch.Before) throw new InvalidDataException($"装备 #{patch.Id} 身份或完整指纹已变化，整批取消。");
            selected.Add(item);
        }
        if (world.EquipmentSets.Sets.Any(set => set.Items.Any(ids.Contains))) throw new InvalidDataException("自定义套装仍使用待淘汰装备，请先调整该套装。");
        var assets = EquipmentRetirementAssets.Prepare(storage, ids); var snapshots = assets.Snapshots;
        var files = new Dictionary<string, string>();
        // 同名经典定义仍保留时，原脚本按名称命中的也是该保留定义。
        var retainedNames = world.ItemInfoList.Where(item => !ids.Contains(item.Index)).Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        var aliases = plan.Select(patch => patch.Name).Where(name => !retainedNames.Contains(name)).ToHashSet(StringComparer.Ordinal);
        bool Retired(string token) => aliases.Contains(token) || aliases.Contains(ChineseText.ItemName(token));
        var replacements = plan.Where(patch => patch.Replacement != 0).ToDictionary(patch => patch.Name, patch =>
        {
            var target = world.GetItemInfo(patch.Replacement);
            if (target == null || ids.Contains(target.Index)) throw new InvalidDataException("替代装备不存在或也被淘汰。");
            return target.Name;
        });
        string ReplaceReferences(string line) => Regex.Replace(line, @"[^\s""<>/,]+", token =>
        {
            if (!Retired(token.Value)) return token.Value;
            var name = aliases.Contains(token.Value) ? token.Value : ChineseText.ItemName(token.Value);
            return replacements.GetValueOrDefault(name) ?? throw new InvalidDataException("淘汰装备缺少已核对的任务/配方替代：" + name);
        });
        foreach (var file in Directory.EnumerateFiles(Path.Combine(paths.World, "Envir"), "*.txt", SearchOption.AllDirectories))
        {
            var before = File.ReadAllText(file); var relative = Path.GetRelativePath(paths.World, file).Replace('\\', '/');
            var drop = relative.StartsWith("Envir/Drops/", StringComparison.Ordinal);
            var rewards = relative.StartsWith("Envir/Quests/", StringComparison.Ordinal) || relative.StartsWith("Envir/Recipe/", StringComparison.Ordinal);
            var after = Regex.Replace(before, @"(?m)^[^\r\n]*(?:\r?\n|$)", match =>
            {
                var line = match.Value.Trim(); if (line.Length == 0) return match.Value;
                if (drop)
                {
                    var value = Regex.Match(line, @"^\d+\s*/\s*\d+\s+(\S+)");
                    if (value.Success && Retired(value.Groups[1].Value)) return "";
                }
                else
                {
                    if (rewards) return ReplaceReferences(match.Value);
                    var first = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    if (first != null && Retired(first)) return "";
                    if (line.Split(new[] { ' ', '\t', '"', '<', '>', '/', ',' }, StringSplitOptions.RemoveEmptyEntries).Any(Retired))
                        return ReplaceReferences(match.Value);
                }
                return match.Value;
            });
            if (after != before) files.Add(file, after);
        }
        foreach (var quest in world.QuestInfoList)
        {
            var file = ProjectPaths.SafePath(Path.Combine(paths.World, "Envir/Quests"), quest.FileName.Replace('\\', '/') + ".txt");
            if (!files.TryGetValue(file, out var text)) continue;
            var revised = new Server.MirDatabase.QuestInfo(); revised.ParseFile(text.Replace("\r\n", "\n").Split('\n').ToList());
            if (revised.CarryItems.Count != quest.CarryItems.Count || revised.ItemTasks.Count != quest.ItemTasks.Count ||
                revised.FixedRewards.Count != quest.FixedRewards.Count || revised.SelectRewards.Count != quest.SelectRewards.Count ||
                revised.FixedRewards.Any(reward => ids.Contains(reward.Item.Index)) || revised.SelectRewards.Any(reward => ids.Contains(reward.Item.Index)))
                throw new InvalidDataException("任务奖励/物品数量未能保持，未删除：" + quest.Name);
        }
        var shop = world.PublicShopCatalog;
        if (shop != null)
        {
            var revised = shop with { Tabs = shop.Tabs.Select(tab => tab with { Products = tab.Products.Where(product => !ids.Contains(product.ItemIndex)).ToArray() }).ToArray() };
            if (shop.Tabs.Sum(tab => tab.Products.Length) != revised.Tabs.Sum(tab => tab.Products.Length)) snapshots.Add(PublicShopCatalogRules.Snapshot, JsonSerializer.SerializeToUtf8Bytes(revised));
        }
        var prices = ItemPriceRules.Current(world);
        if (prices.Items.Any(price => ids.Contains(price.ItemIndex))) snapshots.Add(ItemPriceRules.Snapshot, JsonSerializer.SerializeToUtf8Bytes(prices with { Items = prices.Items.Where(price => !ids.Contains(price.ItemIndex)).ToArray() }));
        byte[] Encode(Action<BinaryWriter> save) { using var bytes = new MemoryStream(); using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) save(writer); return bytes.ToArray(); }
        byte[] Items(IEnumerable<ItemInfo> values) { var items = values.ToArray(); return Encode(writer => { writer.Write(items.Length); foreach (var item in items) item.Save(writer); }); }
        using var input = storage.Read(Envir.DatabasePath); using var copy = new MemoryStream(); input.CopyTo(copy); var original = copy.ToArray();
        var revisedWorld = ClassicEquipmentRevision.ReplaceItemBlock(original, Items(world.ItemInfoList), Items(world.ItemInfoList.Where(item => !ids.Contains(item.Index))));
        if (world.GameShopList.Any(product => ids.Contains(product.ItemIndex)))
        {
            byte[] Goods(IEnumerable<GameShopItem> goods) { var values = goods.ToArray(); return Encode(writer => { writer.Write(values.Length); foreach (var product in values) product.Save(writer); }); }
            revisedWorld = ClassicEquipmentRevision.ReplaceItemBlock(revisedWorld, Goods(world.GameShopList), Goods(world.GameShopList.Where(product => !ids.Contains(product.ItemIndex))));
        }
        if (!original.SequenceEqual(revisedWorld)) snapshots.Add(Envir.DatabasePath, revisedWorld);
        var result = new EquipmentRetirementResult(selected.Count, assets.Items, snapshots.Count, files.Count, "");
        if (checkOnly || snapshots.Count + files.Count == 0) return result;
        var backup = ChineseWorldTranslation.Backup(paths, storage, "equipment-retirement"); var written = new List<string>();
        try
        {
            foreach (var (file, text) in files) { AssetCatalog.AtomicText(file, text); written.Add(file); }
            storage.Transaction(() => { foreach (var (name, data) in snapshots) storage.Write(name, data); });
        }
        catch
        {
            foreach (var file in written) ChineseWorldTranslation.Replace(file, File.ReadAllBytes(Path.Combine(backup, "world", Path.GetRelativePath(paths.World, file))));
            throw;
        }
        return result with { Backup = backup };
    }
}
