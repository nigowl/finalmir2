using System.IO.Compression;
using System.Text.Json;
using Client.MirObjects;
using Mir2.Hosting;
using Server;
using Server.ConsoleHost;
using Server.MirEnvir;

internal static class EquipmentArtAudit
{
    internal static void Run(ProjectPaths paths, string output)
    {
        Directory.SetCurrentDirectory(paths.World);
        using var storage = new SqliteDatabaseStorage(paths.Database); DatabaseStorage.Current = storage;
        try
        {
            var world = Envir.Main; if (!world.LoadDB()) throw new InvalidDataException("无法读取装备定义。");
            var assets = new GameAssets(paths.Assets); var cache = new Dictionary<(string, int), bool>(); var issues = new List<string>(); var samples = 0; var fallbacks = new List<int>();
            bool Visible(string library, int index)
            {
                if (cache.TryGetValue((library, index), out var result)) return result;
                try
                {
                    var bytes = assets.Frame(library, index);
                    if (bytes.Length > 8)
                    {
                        using var gzip = new GZipStream(new MemoryStream(bytes, 8, bytes.Length - 8), CompressionMode.Decompress);
                        using var data = new MemoryStream(); gzip.CopyTo(data); var pixels = data.ToArray();
                        result = Enumerable.Range(0, pixels.Length / 4).Any(i => pixels[i * 4 + 3] != 0);
                    }
                }
                catch (FileNotFoundException) { result = false; }
                return cache[(library, index)] = result;
            }
            var items = world.ItemInfoList.Where(item => item.Type is >= ItemType.Weapon and <= ItemType.Torch).ToArray();
            foreach (var item in items)
            {
                foreach (var library in new[] { "Items", "DNItems" })
                {
                    samples++;
                    if (Visible(library, item.Image)) continue;
                    if (library == "DNItems" && Visible("Items", item.Image)) fallbacks.Add(item.Index);
                    else issues.Add($"#{item.Index} {item.Name}: {library}/{item.Image}");
                }
                if (item.Type is not (ItemType.Weapon or ItemType.Armour)) continue;
                foreach (var role in Enum.GetValues<MirClass>().Where(role => ((int)item.RequiredClass & (1 << (int)role)) != 0))
                foreach (var gender in Enum.GetValues<MirGender>().Where(gender => ((int)item.RequiredGender & (1 << (int)gender)) != 0))
                foreach (var action in new[] { MirAction.Standing, MirAction.Walking, MirAction.Running, MirAction.Struck, MirAction.Die, MirAction.Attack1, MirAction.Attack2, MirAction.Attack3, MirAction.Spell, MirAction.AttackRange1, MirAction.AttackRange2 })
                {
                    var weapon = item.Type == ItemType.Weapon ? item.Shape : role == MirClass.Assassin ? 100 : role == MirClass.Archer ? 200 : 0;
                    var bow = OriginalPlayerArt.HasBow(role, weapon);
                    if (bow && action is MirAction.Attack1 or MirAction.Attack2 or MirAction.Attack3) continue;
                    if (!bow && action is MirAction.AttackRange1 or MirAction.AttackRange2) continue;
                    var art = OriginalPlayerArt.Resolve(role, gender, item.Type == ItemType.Armour ? item.Shape : 0, 0, weapon, action);
                    var definition = assets.FrameDefinitions(art.Body).Frames;
                    if (!definition.TryGetValue(OriginalPlayerArt.Animation(role, weapon, action), out var frame))
                        throw new InvalidDataException("原人体动作定义缺失：" + art.Body + "/" + action);
                    var library = item.Type == ItemType.Armour ? art.Body : art.Weapon;
                    var offset = item.Type == ItemType.Armour ? art.BodyOffset : art.WeaponOffset;
                    for (var direction = 0; direction < 8; direction++)
                    {
                        samples++;
                        if (!Enumerable.Range(0, frame.Count).Any(index => Visible(library, frame.Start + direction * frame.OffSet + index + offset)))
                            issues.Add($"#{item.Index} {item.Name}: {library}/{gender}/{role}/{action}/{direction}");
                    }
                }
            }
            var reuse = items.GroupBy(item => (item.Type, item.Image, item.Shape)).Where(group => group.Count() > 1)
                .Select(group => new { Type = group.Key.Type.ToString(), group.Key.Image, group.Key.Shape, Items = group.Select(item => new { item.Index, item.Name, item.FriendlyName }) });
            File.WriteAllText(output, JsonSerializer.Serialize(new { Equipment = items.Length, Samples = samples, Issues = issues, InventoryFallback = fallbacks, SharedArt = reuse }, new JsonSerializerOptions { WriteIndented = true }));
            if (issues.Count != 0) throw new InvalidDataException($"装备资源发现{issues.Count}处缺失，详见{output}");
            Console.WriteLine($"PASS all equipment art: {items.Length} definitions, {samples} inventory/ground/gender/class/action/direction samples; {fallbacks.Count} original-icon ground fallbacks, original art reuse recorded.");
        }
        finally { DatabaseStorage.Current = null; }
    }
}
