using Client.MirObjects;
using Crystal.Native;
using System.Numerics;
using System.Text.Json;
using Mir2.Hosting;
using Server.ConsoleHost;

internal static class StageObjectChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var template in OriginalObjectGroups.Templates)
        {
            check(template.Height >= 0 && template.Parts.Length > 0 && template.Parts.All(part => part.Width > 0 && part.Height > 0 && (part.DoorOffset == 0 || part.OpenWidth > 0 && part.OpenHeight > 0 && part.OpenSha256.Length == 64) &&
                part.Sha256.Length == 64 && part.Sha256.All(Uri.IsHexDigit)), "视觉分组缺少完整尺寸或原素材指纹");
            foreach (var part in template.Parts)
            {
                var floor = (part.Width, part.Height) is (48, 32) or (96, 64);
                var top = floor ? part.Y * 32 : (part.Y + 1) * 32 - Math.Max(part.Height, part.OpenHeight);
                var bottom = floor ? part.Y * 32 + part.Height : (part.Y + 1) * 32;
                check(top + part.OffsetY >= template.Top && bottom + part.OffsetY <= template.Bottom && part.X * 48 + part.OffsetX >= template.Left &&
                    part.X * 48 + part.OffsetX + part.Width <= template.Right, "整组纹理裁掉原基座底部或开态顶部");
            }
            var map = (MapReader)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MapReader));
            var originX = 5 - template.Parts.Min(part => part.X); var originY = 5 - template.Parts.Min(part => part.Y);
            map.Width = originX + template.Parts.Max(part => part.X) + 6; map.Height = originY + template.Parts.Max(part => part.Y) + 6;
            map.MapCells = new CellInfo[map.Width, map.Height];
            for (var x = 0; x < map.Width; x++) for (var y = 0; y < map.Height; y++) map.MapCells[x, y] = new CellInfo();
            foreach (var part in template.Parts)
                map.MapCells[originX + part.X, originY + part.Y] = new CellInfo { FrontIndex = (short)template.Library, FrontImage = part.Index + 1, FrontAnimationFrame = (byte)part.Animation, FrontAnimationTick = (byte)part.Tick, DoorIndex = part.DoorOffset == 0 ? (byte)0 : (byte)(5 + part.DoorGroup), DoorOffset = (byte)part.DoorOffset };
            var groups = OriginalObjectGroups.Find(map);
            check(groups.Length == 1 && groups[0].X == originX && groups[0].Y == originY && groups[0].Template == template,
                "完整原切片布局未识别为一个物件或偏移不一致");
            var doorPart = template.Parts.FirstOrDefault(part => part.DoorOffset != 0);
            if (doorPart != null)
            {
                var door = map.MapCells[originX + doorPart.X, originY + doorPart.Y]; door.DoorOffset++;
                check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "门的开态偏移不匹配仍升高"); door.DoorOffset--;
                if (template.Parts.Count(part => part.DoorOffset != 0 && part.DoorGroup == doorPart.DoorGroup) > 1)
                {
                    door.DoorIndex++;
                    check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "同一扇门的切片编号不一致仍合组"); door.DoorIndex--;
                }
                var other = template.Parts.FirstOrDefault(part => part.DoorOffset != 0 && part.DoorGroup != doorPart.DoorGroup);
                if (other != null)
                {
                    var saved = door.DoorIndex; door.DoorIndex = map.MapCells[originX + other.X, originY + other.Y].DoorIndex;
                    check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "两扇独立门错误合成同一编号仍升高"); door.DoorIndex = saved;
                }
            }
            foreach (var animated in template.Parts.Where(part => part.Animation != 0))
            {
                check(template.Rigid && animated.DoorOffset == 0 && animated.AnimationSha256?.Length == (animated.Animation & 0x7f) &&
                    animated.AnimationSha256.All(hash => hash.Length == 64 && hash.All(Uri.IsHexDigit)), "动画装饰缺少逐帧指纹或错误合并门态");
                var animationCell = map.MapCells[originX + animated.X, originY + animated.Y]; animationCell.FrontAnimationTick++;
                check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "动画节奏失配仍套用装饰分组"); animationCell.FrontAnimationTick--;
                animationCell.FrontAnimationFrame ^= 0x80;
                check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "动画混合模式失配仍套用装饰分组"); animationCell.FrontAnimationFrame ^= 0x80;
            }
            check(template.Parts.Any(part => part.Animation == 0), "视觉物件没有实体");
            var staticPart = template.Parts.First(part => part.DoorOffset == 0 && part.Animation == 0);
            var target = map.MapCells[originX + staticPart.X, originY + staticPart.Y];
            var original = target.FrontImage; target.FrontImage = 0;
            check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "缺一片的物件被部分升高"); target.FrontImage = original;
            target.FrontIndex++;
            check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "不同素材库被错误拼成一组"); target.FrontIndex--;
            target.DoorIndex = 1;
            check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "门动画错误使用静态高度分组"); target.DoorIndex = 0;
            target.FrontAnimationFrame = 0x80;
            check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "加法/动画帧错误使用静态分组");
            map.Width = originX + template.Parts[0].X;
            check(!OriginalObjectGroups.Find(map).Any(group => group.Template == template), "地图边缘的残缺物件被识别或访问越界");
        }
        foreach (var values in OriginalObjectGroups.Templates.SelectMany(group => group.Parts.SelectMany(part => OriginalObjectGroups.Variants(part).Select(variant => (group.Library, Part: variant)))).GroupBy(value => (value.Library, value.Part.Index)))
            check(values.Select(value => (value.Part.Width, value.Part.Height, value.Part.Sha256)).Distinct().Count() == 1, "同一原帧存在冲突指纹标注");
        byte[] pixels = [8, 8, 8, 128, 8, 8, 8, 255, 80, 90, 80, 128, 0, 0, 0, 0];
        check(OriginalObjectGroups.GroundPixel(pixels, 0) && !OriginalObjectGroups.GroundPixel(pixels, 4) &&
            !OriginalObjectGroups.GroundPixel(pixels, 8) && !OriginalObjectGroups.GroundPixel(pixels, 12),
            "分组把实体深色、彩色半透明或全透明像素错当作地面投影");
        check(OriginalObjectGroups.Frame("Other/Objects", 1360) == null && OriginalObjectGroups.Frame("Map/WemadeMir2/Objects", 999999) == null,
            "未知库或帧错误套用已核对视觉标注");
        var header = new byte[8]; var originalHash = OriginalObjectGroups.Fingerprint(header, pixels); pixels[0]++;
        check(OriginalObjectGroups.Fingerprint(header, pixels) != originalHash, "像素变化仍匹配原素材指纹"); pixels[0]--; header[4]++;
        check(OriginalObjectGroups.Fingerprint(header, pixels) != originalHash, "原帧偏移变化仍匹配视觉脚点");
        Height(check); Rigid(check); CompleteFloors(check);
    }

    internal static void Audit(ProjectPaths paths, Action<bool, string> check)
    {
        var assets = new GameAssets(paths.Assets); var seen = new HashSet<(int, int)>(); var found = new HashSet<string>();
        foreach (var template in OriginalObjectGroups.Templates)
        foreach (var part in template.Parts)
        foreach (var variant in OriginalObjectGroups.Variants(part))
        {
            if (!seen.Add((template.Library, variant.Index))) continue;
            var library = MapTileLibraries.Resolve(template.Library); var bytes = assets.Frame(library, variant.Index);
            var image = SpritePreview.Decode(bytes); OriginalShadowPixels.RestoreAlpha(library, image.Pixels, image.Width, image.Height);
            if (part.Animation != 0)
                check(System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(4)) == part.OffsetX &&
                    System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(6)) == part.OffsetY, "灯晕原偏移与索引裁剪边界不符");
            check(image.Width == variant.Width && image.Height == variant.Height && OriginalObjectGroups.Fingerprint(bytes.AsSpan(0, 8), image.Pixels) == variant.Sha256,
                $"原素材指纹失配：{template.Name}/{variant.Index}");
        }
        var samples = Fixture<SourceSample[]>("StageObjectSamples.json");
        var maps = Fixture<string[]>("StageObjectMaps.json").Concat(new[] { "0122" }).Distinct().ToArray();
        foreach (var name in maps)
        {
            var map = new MapReader(assets.MapPath(name)); var watch = System.Diagnostics.Stopwatch.StartNew();
            var groups = OriginalObjectGroups.Find(map); watch.Stop(); foreach (var group in groups) found.Add(group.Template.Name);
            foreach (var sample in samples.Where(sample => sample.Map == name))
            {
                var template = OriginalObjectGroups.Templates.Single(template => template.Name == sample.Name);
                check(template.Library == sample.Library && template.Parts.Length == sample.PartCount &&
                    template.Parts.Min(part => part.Index) == sample.FrameMin && template.Parts.Max(part => part.Index) == sample.FrameMax,
                    "已核对建筑的原片清单发生缩减或换库：" + sample.Name);
                check(groups.Any(group => group.Template.Name == sample.Name && group.X == sample.X && group.Y == sample.Y),
                    "完整建筑未在独立原图坐标夹具命中：" + sample.Name);
            }
            Console.WriteLine($"INDEX map={name} groups={groups.Length} rigid={groups.Count(group => group.Template.Rigid)} parts={groups.Sum(group => group.Template.Parts.Length)} matchCPU={watch.Elapsed.TotalMilliseconds:F2}ms");
        }
        foreach (var template in OriginalObjectGroups.Templates) check(found.Contains(template.Name), "索引未在参考原图命中：" + template.Name);
        Console.WriteLine($"PASS source object index: {OriginalObjectGroups.Templates.Length} layouts and {seen.Count} original closed/open/animated frames, {maps.Length} read-only maps.");
    }

    private sealed record SourceSample(string Name, string Map, int X, int Y, int PartCount, int Library, int FrameMin, int FrameMax);

    private static T Fixture<T>(string name)
    {
        using var stream = typeof(StageObjectChecks).Assembly.GetManifestResourceStream("Compatibility.Fixtures." + name)
            ?? throw new InvalidDataException("缺少建筑原图回归夹具：" + name);
        return JsonSerializer.Deserialize<T>(stream) ?? throw new InvalidDataException("建筑原图夹具为空：" + name);
    }

    private static void CompleteFloors(Action<bool, string> check)
    {
        // 独立记录已目视核对的原地表片，避免只验证已标注片而漏掉整段台阶。
        (string Name, int[] Frames)[] fixtures = [
            ("city-0-898", [5232, 5233]),
            ("city-0-1648", [5275, 5276, 5277, 5278, 5279, 5285]),
            ("city-3-363", [5229]),
            ("city-3-523", [3073, 3074, 3075, 3076, 3077, 3078, 3079, 3080]),
            ("city-3-526", [5082, 5083, 5084, 5085, 5086]),
            ("city-3-669", [4677, 4678, 4679]),
            ("city-3-711", [6210]),
            ("city-3-746", [4136, 4137, 4138, 4372, 4373, 4374, 4375, 4376, 4377, 4378, 4379, 4380, 4381, 4382, 4383, 4384, 4385, 4386, 4387, 4388, 4389, 4390, 4391, 4392]),
            ("city-3-801", [4725, 4726, 4727, 4728]),
            ("city-3-836", [7046, 7047, 7048, 7051, 7052, 7053, 7055]),
            ("city-3-837", [8974, 8975, 8976, 8977, 8978, 8979, 8980, 8981]),
            ("city-3-899", [4535]),
            ("city-3-903", [1216]),
            ("city-4-112", [1919, 1920, 1921]),
            ("city-4-131", [6558]),
            ("city-5-76", [4284, 4285]),
            ("city-5-95", [4185, 4186]),
            ("city-11-400", [7837, 7838]),
            ("city-11-447", [7789, 7790, 7791, 7823]),
        ];
        foreach (var (name, frames) in fixtures)
        {
            var template = OriginalObjectGroups.Templates.Single(template => template.Name == name);
            foreach (var frame in frames)
                check(template.Parts.Any(part => part.Index == frame && (part.Width, part.Height) is (48, 32) or (96, 64)),
                    "完整建筑遗漏门槛/台阶/基座/原阴影片：" + name + "/" + frame);
        }
    }

    private static void Rigid(Action<bool, string> check)
    {
        var focus = new Vector2(504, 379);
        foreach (var y in new[] { -1800f, -800, 0, 379, 700, 2000 })
        {
            var foot = new Vector2(600, y); var scale = StageProjection.Scale(y, focus.Y);
            check(StageProjection.ProjectRigid(foot, foot, focus) == StageProjection.Project(foot, focus), "刚性建筑移动了共同脚点");
            foreach (var height in new[] { 32f, 240, 700, 1400 })
            {
                var a = foot + new Vector2(-600, -height); var b = foot + new Vector2(600, -height);
                var pa = StageProjection.ProjectRigid(a, foot, focus); var pb = StageProjection.ProjectRigid(b, foot, focus);
                var middle = StageProjection.ProjectRigid((a + b) / 2, foot, focus);
                check(Math.Abs(pa.Y - pb.Y) < .001f && Vector2.Distance(middle, (pa + pb) / 2) < .001f, "大屋顶直线弯曲或切片比例不一致");
                check(Math.Abs(Vector2.Distance(pa, pb) - 1200 * scale) < .002f &&
                    Math.Abs(Vector2.Distance(StageProjection.ProjectRigid(a + new Vector2(0, height), foot, focus), pa) - height * scale) < .002f,
                    "建筑超过旧高度上限后宽高不再同比例");
            }
        }
    }

    private static void Height(Action<bool, string> check)
    {
        var focus = new Vector2(504, 379);
        foreach (var y in new[] { -800f, 0, 379, 700, 2000 })
        {
            var foot = new Vector2(600, y);
            check(StageProjection.ProjectElevated(foot, foot, 400, focus) == StageProjection.Project(foot, focus), "视觉高度移动了物件脚点");
            var below = foot + new Vector2(100, 80);
            check(StageProjection.ProjectElevated(below, foot, 400, focus) == StageProjection.Project(below, focus), "脚点下方的地面被升高");
            var top = foot - new Vector2(0, 240);
            var lifted = StageProjection.ProjectElevated(top, foot, 400, focus);
            var expected = StageProjection.Project(foot, focus) - new Vector2(0, 240 * StageProjection.Scale(foot.Y, focus.Y));
            check(Vector2.Distance(lifted, expected) < .001f, "同一物件的实体高度没有共用脚点比例");
            check(StageProjection.ProjectElevated(top, foot, 0, focus) == StageProjection.Project(top, focus), "零高度未恢复连续地面投影");
            var previous = float.NegativeInfinity;
            for (var row = -500; row <= 100; row += 8)
            {
                var projected = StageProjection.ProjectElevated(foot + new Vector2(96, row), foot, 240, focus);
                check(float.IsFinite(projected.X) && float.IsFinite(projected.Y) && projected.Y > previous, "高度边界不连续或反转切片顺序");
                previous = projected.Y;
            }
        }
    }
}
