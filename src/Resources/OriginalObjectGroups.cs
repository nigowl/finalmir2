using System.Text.Json;

namespace Client.MirObjects;

// 原素材的视觉标注，不包含碰撞、寻路或玩法属性。
public static class OriginalObjectGroups
{
    public sealed record Part(int X, int Y, int Index, int Width, int Height, string Sha256,
        int DoorOffset = 0, int OpenWidth = 0, int OpenHeight = 0, string OpenSha256 = "", int DoorGroup = 0, int Animation = 0, int Tick = 0, string[] AnimationSha256 = null, int OffsetX = 0, int OffsetY = 0);
    public sealed record Template(string Name, int Library, float FootX, float FootY, float Height, Part[] Parts, bool Rigid = false)
    {
        public int Left { get; } = Parts.Min(part => part.X * 48 + part.OffsetX);
        public int Right { get; } = Parts.Max(part => part.X * 48 + Math.Max(part.Width, part.OpenWidth) + part.OffsetX);
        public int Top { get; } = Parts.Min(part => ((part.Width, part.Height) is (48, 32) or (96, 64) ? part.Y * 32 : (part.Y + 1) * 32 - Math.Max(part.Height, part.OpenHeight)) + part.OffsetY);
        public int Bottom { get; } = Parts.Max(part => ((part.Width, part.Height) is (48, 32) or (96, 64) ? part.Y * 32 + part.Height : (part.Y + 1) * 32) + part.OffsetY);
    }
    public sealed record Instance(Template Template, int X, int Y);
    public static readonly Template[] Templates = Read();
    private static readonly Dictionary<(int Library, int Index), Template[]> anchors = Templates
        .GroupBy(group => (group.Library, group.Parts[0].Index)).ToDictionary(group => group.Key, group => group.ToArray());
    private static readonly Dictionary<(string Library, int Index), Part> frames = Frames()
        .GroupBy(value => (value.Library, value.Part.Index)).ToDictionary(group => group.Key, group => group.First().Part);

    private static IEnumerable<(string Library, Part Part)> Frames()
    {
        foreach (var group in Templates)
        foreach (var part in group.Parts)
        {
            var library = MapTileLibraries.Resolve(group.Library);
            foreach (var variant in Variants(part)) yield return (library, variant);
        }
    }

    public static IEnumerable<Part> Variants(Part part)
    {
        if (part.Animation != 0)
        {
            for (var frame = 0; frame < (part.Animation & 0x7f); frame++)
                yield return part with { Index = part.Index + frame, Sha256 = part.AnimationSha256[frame] };
            yield break;
        }
        yield return part;
        if (part.DoorOffset != 0) yield return part with { Index = part.Index + part.DoorOffset,
            Width = part.OpenWidth, Height = part.OpenHeight, Sha256 = part.OpenSha256 };
    }

    private static Template[] Read()
    {
        using var stream = typeof(OriginalObjectGroups).Assembly.GetManifestResourceStream("Mir2.Resources.OriginalObjectGroups.json")
            ?? throw new InvalidDataException("缺少原素材视觉分组。");
        return JsonSerializer.Deserialize<Template[]>(stream) ?? throw new InvalidDataException("原素材视觉分组为空。");
    }

    public static Part Frame(string library, int index) => frames.GetValueOrDefault((library, index));

    public static Instance[] Find(MapReader map)
    {
        var candidatesFound = new List<Instance>();
        for (var y = 0; y < map.Height; y++)
        for (var x = 0; x < map.Width; x++)
        {
            var cell = map.MapCells[x, y];
            if (!anchors.TryGetValue((cell.FrontIndex, (cell.FrontImage & 0x7fff) - 1), out var candidates)) continue;
            foreach (var template in candidates)
            {
                var first = template.Parts[0]; var originX = x - first.X; var originY = y - first.Y;
                if (!template.Parts.All(part => Matches(map, template.Library, part, originX, originY))) continue;
                var doors = template.Parts.Where(part => part.DoorOffset != 0).GroupBy(part => part.DoorGroup)
                    .Select(group => group.Select(part => map.MapCells[originX + part.X, originY + part.Y].DoorIndex).Distinct().ToArray()).ToArray();
                if (doors.Any(group => group.Length != 1) || doors.Select(group => group[0]).Distinct().Count() != doors.Length) continue;
                candidatesFound.Add(new Instance(template, originX, originY));
            }
        }
        // 先取完整大组，避免扫描到小附件时抢占整栋建筑的原片。
        var groups = new List<Instance>(); var occupied = new HashSet<(int X, int Y)>();
        foreach (var instance in candidatesFound.OrderByDescending(group => group.Template.Parts.Length))
        {
            if (instance.Template.Parts.Any(part => occupied.Contains((instance.X + part.X, instance.Y + part.Y)))) continue;
            groups.Add(instance);
            foreach (var part in instance.Template.Parts) occupied.Add((instance.X + part.X, instance.Y + part.Y));
        }
        return groups.ToArray();
    }

    private static bool Matches(MapReader map, int library, Part part, int x, int y)
    {
        x += part.X; y += part.Y;
        if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return false;
        var cell = map.MapCells[x, y];
        return cell.FrontIndex == library && (cell.FrontImage & 0x7fff) - 1 == part.Index && cell.DoorOffset == part.DoorOffset && (part.DoorOffset == 0 ? cell.DoorIndex == 0 : cell.DoorIndex != 0) && cell.FrontAnimationFrame == part.Animation && (part.Animation == 0 || cell.FrontAnimationTick == part.Tick);
    }

    public static string Fingerprint(ReadOnlySpan<byte> header, byte[] pixels)
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        hash.AppendData(header); hash.AppendData(pixels);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public static bool GroundPixel(byte[] pixels, int offset) => pixels[offset + 3] == 128 &&
        pixels[offset] <= 16 && pixels[offset + 1] <= 16 && pixels[offset + 2] <= 16;
}
