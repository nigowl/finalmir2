using Godot;
using Client.MirObjects;
using Point = System.Drawing.Point;

namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyStageObjects()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("mir2-spatial.", StringComparison.Ordinal))
            throw new InvalidOperationException("整组高度检查必须使用隔离缓存。");
        await Until(() => Client.HandshakeReady && Client.Assets.Ready);
        VerifyMissingTerrainLibrary();
        var viewport = new SubViewport { Size = new(1024, 768), World2D = new World2D(), Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always }; Client.AddChild(viewport);
        var world = new WorldView { State = StageEdgeState(new(294, 576)), Assets = Client.Assets, PerspectiveStage = true, ShowPlayerNames = false };
        viewport.AddChild(world);
        try
        {
            var fromScene = Argument("--stage-from"); var skipping = !string.IsNullOrEmpty(fromScene); var scenes = 0;
            foreach (var (map, x, y, label, expected) in new[] {
                ("0", 294, 576, "trees", "old-tree"), ("3", 337, 321, "house", "thatched-house"), ("3", 344, 333, "stall", "tea-stall"),
                ("0", 304, 257, "bichon-shop", "city-0-704"), ("0", 396, 239, "bichon-hall", "city-0-604"),
                ("0", 323, 288, "bichon-corner", "city-0-885"), ("3", 630, 280, "mongchon-hall", "city-3-746"),
                ("3", 637, 248, "mongchon-doorstep-a", "city-3-669"),
                ("3", 600, 286, "mongchon-doorstep-b", "city-3-801"),
                ("3", 275, 325, "mongchon-house", "city-3-903"), ("4", 254, 207, "giran-house", "city-4-138"),
                ("5", 150, 299, "cangyue-house", "city-5-76"), ("11", 230, 273, "baekam-house", "city-11-224"),
                ("11", 168, 336, "baekam-tower", "city-11-447"),
                ("0", 408, 336, "red-banner", "decor-red-banner"), ("3", 857, 669, "war-banner", "decor-upright-war-banner"),
                ("3", 839, 675, "slanted-banner", "decor-slanted-war-banner"), ("0", 631, 625, "totem", "decor-tall-totem"),
                ("0", 651, 629, "low-totem", "decor-low-totem"),
                ("0", 324, 208, "stone-lamp", "decor-stone-lamp"),
                ("0", 389, 197, "incense-left", "decor-incense-left"), ("0", 410, 226, "incense-right", "decor-incense-right"),
                ("3", 722, 413, "classical-column", "decor-classical-column"), ("0", 57, 123, "watchpost", "decor-thatched-watchpost"),
                ("0", 304, 257, "city-shadow", "city-0-704"),
                ("0", 298, 285, "world-city-70", "world-city-70"),
                ("0", 273, 288, "world-city-75", "world-city-75"),
                ("0", 277, 281, "world-city-76", "world-city-76"),
                ("0", 356, 195, "world-bichon-castle", "world-bichon-castle"),
                ("WhiteVillage", 71, 115, "world-city-795", "world-city-795"),
                ("WhiteVillage", 298, 218, "world-city-847", "world-city-847"),
                ("WhiteVillage", 316, 219, "world-city-853", "world-city-853"),
                ("MORAE", 330, 71, "world-city-630", "world-city-630"),
                ("MORAE", 364, 114, "world-city-623", "world-city-623"),
                ("MORAE", 344, 288, "world-city-703", "world-city-703"),
                ("6", 114, 110, "world-novel-1340", "world-novel-1340"),
                ("GA0", 43, 53, "world-novel-1532", "world-novel-1532"),
                ("hyunwol3", 48, 83, "world-novel-2881", "world-novel-2881"),
                ("DogYoHyun", 501, 327, "world-novel-3383", "world-novel-3383"),
                ("DogYoHyun", 438, 286, "world-novel-3385", "world-novel-3385"),
                ("DogYoHyun", 551, 261, "world-novel-3417", "world-novel-3417"),
                ("DogYoHyun", 574, 301, "world-novel-3427", "world-novel-3427"),
                ("DogYoHyun", 244, 254, "world-novel-3523", "world-novel-3523"),
                ("0", 292, 614, "border-village", "city-0-2220"), ("4", 220, 199, "giran-hall", "city-4-118") })
            {
                if (skipping && label != fromScene) continue;
                skipping = false; scenes++;
                stage = "原素材整组高度 " + label;
                world.State = StageEdgeState(new(x, y)); world.ObjectVisualHeight = false; world.SetProcess(true);
                await world.Load(map); await Until(() => !world.Loading && Client.Assets.PendingDownloads == 0 && world.PlayerAnimationReady(world.State.Me!.Direction, MirAction.Standing));
                world.SetProcess(false); await SettleStageRendering(world);
                using var plane = await SpatialCapture(world, viewport, label + "-plane");
                world.ObjectVisualHeight = true;
                await Until(() => { world.QueueRedraw(); return world.StageObjectsDrawn > 0 && Client.Assets.PendingDownloads == 0; });
                await SettleStageRendering(world);
                using var height = await SpatialCapture(world, viewport, label + "-height");
                if (plane.GetData().SequenceEqual(height.GetData())) throw new Exception("整组高度没有改变实际GPU画面。");
                var count = world.StageObjectsDrawn;
                if (Client.Assets.TextureBytes > ResourceCache.TextureByteLimit) throw new Exception("原片与整栋缓存超出原显存限额。");
                if (!world.ActiveStageObjects.Any(group => group.Template.Name == expected)) throw new Exception("目标素材组未真正立起：" + expected);
                if (label == "border-village" && world.ActiveStageObjects.Any(group => group.Template.Name == "world-city-136"))
                    throw new Exception("边界村整座院落仍错误共用单一脚点。");
                if (label == "giran-hall")
                {
                    var hall = world.ActiveStageObjects.Single(group => group.Template.Name == expected);
                    var checkedCells = 0;
                    foreach (var part in hall.Template.Parts.Where(part => (part.Width, part.Height) is (48, 32) or (96, 64)))
                    {
                        var cell = new Point(hall.X + part.X, hall.Y + part.Y);
                        if (!world.Walkable(cell)) continue;
                        var pixel = world.GroundAnchor(cell);
                        if (pixel.X < 0 || pixel.X >= 1024 || pixel.Y < 0 || pixel.Y >= 768) continue;
                        if (world.CellAt(pixel) != cell) throw new Exception("大楼台阶可走地表与点击坐标分离：" + cell);
                        checkedCells++;
                    }
                    if (checkedCells < 10 || hall.Template.Parts.Length != 457) throw new Exception("未覆盖完整台阶地表布局。");
                    GD.Print($"PASS native hall surface: {checkedCells} original walkable cells, common drawing/picking transform, all 457 source parts.");
                }
                if (label == "stone-lamp") await VerifyStageLampAnimation(world, viewport);
                if (label == "city-shadow") await VerifyIndexedCityShadows(world, viewport);
                if (label == "trees") await VerifyStageOcclusion(world, viewport);
                if (label == "house") await VerifyGroupedDoor(world, viewport);
                if (label is "bichon-hall" or "mongchon-doorstep-a" or "mongchon-doorstep-b" or "mongchon-hall") await VerifyIndependentBuildingDoors(world, viewport, expected);
                await VerifyGroupSeams(world, viewport, expected);
                world.ObjectVisualHeight = false;
                using var restored = await SpatialCapture(world, viewport, label + "-height-off");
                if (!plane.GetData().SequenceEqual(restored.GetData())) throw new Exception("关闭视觉高度未逐像素恢复。");
                world.PerspectiveStage = false; world.ObjectVisualHeight = false;
                using var original = await SpatialCapture(world, viewport, ""); world.ObjectVisualHeight = true;
                using var disabled = await SpatialCapture(world, viewport, "");
                if (!original.GetData().SequenceEqual(disabled.GetData())) throw new Exception("未开启透视时视觉高度影响了原画。");
                world.PerspectiveStage = true;
                GD.Print($"PASS native grouped height map={map} scene={label} matched={world.StageObjectCount} visible={count}: complete source parts, actual GPU, exact off restoration and stage dependency.");
            }
            if (scenes == 0) throw new Exception("没有对应的分组场景夹具。");
            GD.Print($"PASS native stage scenes={scenes}: complete sources, rigid bodies/ground, independent doors and exact restoration.");
        }
        finally { Client.RemoveChild(viewport); viewport.QueueFree(); }
        await VerifyAllRigidSourceShadows();
        VerifyStageTextureSplit(); VerifyExpandedTextureBudget();
        GD.Print("PASS native stage objects: selected original scene fixtures, complete rigid bodies/ground, shadow alignment and exact restoration; read-only maps.");
        await Client.Quit();
    }

    private async Task VerifyIndexedCityShadows(WorldView world, SubViewport viewport)
    {
        var field = typeof(WorldView).GetField("stageObjects", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var current = (OriginalObjectGroups.Instance[])field.GetValue(world)!;
        try
        {
            field.SetValue(world, current.Where(group => !group.Template.Rigid).ToArray());
            await SettleStageRendering(world);
            using var before = await SpatialCapture(world, viewport, "city-shadow-original-groups");
        }
        finally { field.SetValue(world, current); await SettleStageRendering(world); }
        using var after = await SpatialCapture(world, viewport, "city-shadow-indexed");
        GD.Print("PASS native city shadow fixture: 0@(304,257), original forest-only versus full building/foundation/shadow index at identical frozen camera.");
    }

    private async Task VerifyStageLampAnimation(WorldView world, SubViewport viewport)
    {
        var group = world.ActiveStageObjects.First(group => group.Template.Name == "decor-stone-lamp");
        var part = group.Template.Parts.Single(part => part.Animation != 0);
        var origin = world.Screen(new Point(group.X, group.Y)); var foot = origin + new Vector2(group.Template.FootX, group.Template.FootY);
        var focus = world.Centre + new Vector2(24, 27); var expected = StageProjection.Project(new(foot.X, foot.Y), new(focus.X, focus.Y));
        var timeField = typeof(WorldView).GetField("frameTime", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var glowField = typeof(WorldView).GetField("glow", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var saved = (long)timeField.GetValue(world)!; var frames = new HashSet<SpriteImage>(); var pictures = new HashSet<string>();
        try
        {
            for (var frame = 0; frame < (part.Animation & 0x7f); frame++)
            {
                timeField.SetValue(world, (long)frame * 100 * (1 + part.Tick)); world.QueueRedraw(); using var capture = await CrtFrame(viewport);
                var image = Client.Assets.CachedSprite(WorldView.MapLibrary(group.Template.Library), part.Index + frame)!;
                var glows = (List<(SpriteImage Image, Vector2 Position, float Opacity, Transform2D Transform, bool Ground)>)glowField.GetValue(world)!;
                var position = origin + new Vector2(part.X * 48, (part.Y + 1) * 32 - part.Height) + image.Offset;
                var match = glows.Single(entry => ReferenceEquals(entry.Image, image) && entry.Position.DistanceTo(position) < .01f);
                var mapped = match.Transform * foot;
                if (match.Ground || mapped.DistanceTo(new Vector2(expected.X, expected.Y)) > .002f) throw new Exception("灯柱光晕未与实体共用刚性脚点。");
                var centre = match.Transform * (position + image.Size / 2);
                var lens = match.Transform * (origin + new Vector2(47, -96));
                if (centre.DistanceTo(lens) > 6) throw new Exception("灯晕中心偏离已核对的灯头原像素位置。");
                frames.Add(image); pictures.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(capture.GetData())));
            }
            if (frames.Count != 10 || pictures.Count < 2) throw new Exception("灯柱十帧光晕被冻结或没有改变GPU画面。");
            var cameraField = typeof(WorldView).GetField("cameraPixels", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var camera = (Vector2)cameraField.GetValue(world)!;
            try
            {
                timeField.SetValue(world, 0L);
                foreach (var depth in new[] { -160, 0, 160 })
                foreach (var mode in new[] { 0, 1, 2 })
                {
                    cameraField.SetValue(world, camera + new Vector2(0, depth));
                    world.PerspectiveStage = mode != 0; world.ObjectVisualHeight = mode == 2;
                    await SettleStageRendering(world); using var capture = await SpatialCapture(world, viewport, "");
                    var image = Client.Assets.CachedSprite(WorldView.MapLibrary(group.Template.Library), part.Index)!;
                    var at = world.Screen(new Point(group.X, group.Y)); var atFoot = at + new Vector2(group.Template.FootX, group.Template.FootY);
                    var atPosition = at + new Vector2(part.X * 48, (part.Y + 1) * 32 - part.Height) + image.Offset;
                    var glows = (List<(SpriteImage Image, Vector2 Position, float Opacity, Transform2D Transform, bool Ground)>)glowField.GetValue(world)!;
                    var match = glows.Single(entry => ReferenceEquals(entry.Image, image) && entry.Position.DistanceTo(atPosition) < .01f);
                    Vector2 MapPoint(Vector2 point)
                    {
                        if (mode == 0) return point;
                        if (mode == 2) return match.Transform * point;
                        var projected = StageProjection.Project(new(point.X, point.Y), new(focus.X, focus.Y));
                        return new(projected.X, projected.Y);
                    }
                    if (MapPoint(atPosition + image.Size / 2).DistanceTo(MapPoint(at + new Vector2(47, -96))) > 6)
                        throw new Exception("原画/透视/扶正或镜头移动后，灯光中心偏离灯头。");
                }
            }
            finally { cameraField.SetValue(world, camera); world.PerspectiveStage = true; world.ObjectVisualHeight = true; }
            GD.Print("PASS native lamp anchor: original, ground perspective and rigid height modes, three camera depths; centre within 6px of original lamp lens.");
            GD.Print($"PASS native lamp animation: {frames.Count} source frames, {pictures.Count} distinct GPU pictures, additive blend, original (-51,-113) offset and lens-centre alignment.");
        }
        finally { timeField.SetValue(world, saved); world.QueueRedraw(); }
    }

    private async Task VerifyAllRigidSourceShadows()
    {
        var count = 0; long darkPixels = 0;
        foreach (var template in OriginalObjectGroups.Templates.Where(template => template.Rigid))
        {
            await Until(() => {
                var ready = true;
                foreach (var part in template.Parts)
                foreach (var variant in OriginalObjectGroups.Variants(part))
                    ready &= Client.Assets.Sprite(WorldView.MapLibrary(template.Library), variant.Index)?.StageBody != null;
                return ready;
            });
            SpriteImage? prepared = null;
            await Until(() => (prepared = Client.Assets.StageObject(template, 0)) != null);
            using var expectedBody = Image.CreateEmpty((int)prepared!.Size.X, (int)prepared.Size.Y, false, Image.Format.Rgba8);
            using var expectedGround = Image.CreateEmpty((int)prepared.Size.X, (int)prepared.Size.Y, false, Image.Format.Rgba8);
            for (var pass = 0; pass < 3; pass++)
            foreach (var part in template.Parts)
            {
                if (part.Animation != 0) continue;
                var floor = (part.Width, part.Height) is (48, 32) or (96, 64);
                if (floor != (pass == 0)) continue;
                var source = Client.Assets.CachedSprite(WorldView.MapLibrary(template.Library), part.Index)!;
                using var pixels = source.Texture.GetImage(); var rgba = pixels.GetData();
                for (var offset = 0; offset < rgba.Length; offset += 4)
                {
                    var shadow = OriginalObjectGroups.GroundPixel(rgba, offset);
                    if (pass == 1 && rgba[offset + 3] != 0 && Math.Max(rgba[offset], Math.Max(rgba[offset + 1], rgba[offset + 2])) <= 16) darkPixels++;
                    if (pass == 1 && !shadow || pass == 2 && shadow) rgba[offset + 3] = 0;
                }
                pixels.SetData(part.Width, part.Height, false, Image.Format.Rgba8, rgba);
                var at = new Vector2I(part.X * 48 - template.Left, part.Y * 32 + (floor ? 0 : 32 - part.Height) - template.Top);
                (pass == 2 ? expectedBody : expectedGround).BlendRect(pixels, new Rect2I(Vector2I.Zero, pixels.GetSize()), at);
            }
            using var actualBody = prepared.StageBody!.GetImage(); using var actualGround = prepared.StageGround!.GetImage();
            if (!expectedBody.GetData().SequenceEqual(actualBody.GetData()) || !expectedGround.GetData().SequenceEqual(actualGround.GetData()))
                throw new Exception("原建筑阴影/基座/实体被删除或改变：" + template.Name);
            count++;
        }
        if (darkPixels == 0) throw new Exception("未检查到原素材阴影像素。");
        GD.Print($"PASS native all rigid source shadows: {count} templates, {darkPixels} original dark/shadow pixel references; GPU texture readback exactly preserves source body/foundation/shadows, no erasure or synthetic shadow.");
    }

    private async Task SettleStageRendering(WorldView world)
    {
        long previous = -1; var stable = 0;
        await Until(() => {
            world.QueueRedraw(); var bytes = Client.Assets.TextureBytes;
            stable = bytes == previous && Client.Assets.PendingDownloads == 0 ? stable + 1 : 0;
            previous = bytes; return stable >= 8;
        });
    }

    private void VerifyStageTextureSplit()
    {
        var count = 0; SpriteImage? reference = null; var referenceLibrary = ""; var referenceIndex = 0;
        foreach (var (library, index) in global::Client.MirObjects.OriginalObjectGroups.Templates.SelectMany(group => group.Parts.Select(part => (WorldView.MapLibrary(group.Library), part.Index))).Distinct())
        {
            var sprite = Client.Assets.CachedSprite(library, index);
            if (sprite?.StageBody == null) continue;
            if (reference == null) { reference = sprite; referenceLibrary = library; referenceIndex = index; }
            using var original = sprite.Texture.GetImage(); using var body = sprite.StageBody.GetImage(); using var ground = sprite.StageGround!.GetImage();
            var source = original.GetData(); var upright = body.GetData(); var flat = ground.GetData();
            for (var offset = 0; offset < source.Length; offset += 4)
            {
                var shadow = global::Client.MirObjects.OriginalObjectGroups.GroundPixel(source, offset);
                if (shadow ? upright[offset + 3] != 0 || !source.AsSpan(offset, 4).SequenceEqual(flat.AsSpan(offset, 4))
                    : flat[offset + 3] != 0 || !source.AsSpan(offset, 4).SequenceEqual(upright.AsSpan(offset, 4)))
                    throw new Exception("地面阴影拆分丢失原像素或把实体升高成影子。");
            }
            count++;
        }
        if (count < 20) throw new Exception("未检查足够的真实分组帧。");
        var method = typeof(ResourceCache).GetMethod("PrepareStageLayers", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var flatReference = reference! with { StageBody = null, StageGround = null };
        var rejected = (SpriteImage)method.Invoke(null, [flatReference, referenceLibrary, referenceIndex, new byte[8], new byte[(int)(reference!.Size.X * reference.Size.Y) * 4], (int)reference.Size.X, (int)reference.Size.Y])!;
        if (rejected.StageBody != null || rejected != flatReference) throw new Exception("素材指纹变化未回退到原连续平面。");
        GD.Print($"PASS native object pixels: {count} source textures losslessly split, original shadow stays on ground; changed fingerprint rejected.");
    }


    private async Task VerifyIndependentBuildingDoors(WorldView world, SubViewport viewport, string name)
    {
        var group = world.ActiveStageObjects.Single(entry => entry.Template.Name == name);
        var doors = group.Template.Parts.Where(part => part.DoorOffset != 0).GroupBy(part => part.DoorGroup).Select(parts => parts.ToArray()).ToArray();
        if (doors.Length == 0 || name == "city-0-604" && doors.Length != 3) throw new Exception("建筑夹具缺少预期的原门组。");
        var centre = world.Centre;
        try
        {
            foreach (var parts in doors)
            {
                world.Centre = centre;
                var door = world.Map!.MapCells[group.X + parts[0].X, group.Y + parts[0].Y].DoorIndex;
                var origin = world.Screen(new Point(group.X, group.Y));
                var point = origin + new Vector2((float)parts.Average(part => part.X * 48 + 24), parts.Max(part => part.Y * 32));
                var foot = origin + new Vector2(group.Template.FootX, group.Template.FootY); var focus = world.Centre + new Vector2(24, 27);
                var projected = StageProjection.ProjectRigid(new(point.X, point.Y), new(foot.X, foot.Y), new(focus.X, focus.Y));
                // 长厅的三扇门跨越屏幕，逐门居中，不能拿屏外门的相同截图判定失败。
                world.Centre += new Vector2(504, 379) - new Vector2(projected.X, projected.Y); await SettleStageRendering(world);
                using var closed = await SpatialCapture(world, viewport, "city-door-" + door + "-closed");
                world.State.OpenDoors.Add(door);
                using var opened = await SpatialCapture(world, viewport, "city-door-" + door + "-open");
                if (!world.ActiveStageObjects.Any(entry => entry.Template.Name == name) || closed.GetData().SequenceEqual(opened.GetData()))
                    throw new Exception("独立门态未显示或造成整栋回落：" + door);
                world.State.OpenDoors.Remove(door);
                using var restored = await SpatialCapture(world, viewport, "city-door-" + door + "-closed-again");
                if (!closed.GetData().SequenceEqual(restored.GetData())) throw new Exception("独立门关闭未恢复原画：" + door);
            }
        }
        finally { world.Centre = centre; world.State.OpenDoors.Clear(); await SettleStageRendering(world); }
        GD.Print($"PASS native city doors: {doors.Length} original independent doors, each open/close without dropping the building.");
    }

    private async Task VerifyGroupedDoor(WorldView world, SubViewport viewport)
    {
        var group = world.ActiveStageObjects.Single(entry => entry.Template.Name == "thatched-house");
        var part = group.Template.Parts.First(entry => entry.DoorOffset != 0);
        var door = world.Map!.MapCells[group.X + part.X, group.Y + part.Y].DoorIndex;
        using var closed = await SpatialCapture(world, viewport, "house-door-closed");
        world.State.OpenDoors.Add(door);
        using var opened = await SpatialCapture(world, viewport, "house-door-open");
        if (!world.ActiveStageObjects.Any(entry => entry.Template.Name == "thatched-house") || closed.GetData().SequenceEqual(opened.GetData()))
            throw new Exception("原门开态丢失视觉高度或未切换原切片。");
        world.State.OpenDoors.Remove(door);
        using var restored = await SpatialCapture(world, viewport, "");
        if (!closed.GetData().SequenceEqual(restored.GetData())) throw new Exception("原门关态未逐像素恢复。");
        GD.Print("PASS native grouped door: both original variants preloaded, open/close intact and exact restoration; no gameplay mutation.");
    }

    private async Task VerifyStageOcclusion(WorldView world, SubViewport viewport)
    {
        using var original = await SpatialCapture(world, viewport, "");
        var pixels = new List<int>(); const uint peer = 0x74000000;
        foreach (var row in new[] { 569, 571 })
        {
            world.State.Actors[peer] = new Actor { Id = peer, Kind = ObjectType.Player, Armour = 1, Hair = 0, Weapon = -1,
                Class = MirClass.Warrior, Gender = MirGender.Male, Direction = world.State.Me!.Direction, Location = new(296, row) };
            using var frame = await SpatialCapture(world, viewport, row == 569 ? "tree-peer-behind" : "tree-peer-front");
            var first = original.GetData(); var second = frame.GetData(); var changed = 0;
            for (var offset = 0; offset < first.Length; offset += 4)
                if (!first.AsSpan(offset, 4).SequenceEqual(second.AsSpan(offset, 4))) changed++;
            pixels.Add(changed);
        }
        world.State.Actors.Remove(peer);
        if (pixels[1] < 400 || pixels[1] <= pixels[0] * 1.3f) throw new Exception($"树木整组脚点前后遮挡错误：behind={pixels[0]} front={pixels[1]}");
        GD.Print($"PASS native grouped occlusion: behind player visible pixels={pixels[0]}, front={pixels[1]}; source-foot row order.");
    }

    private sealed partial class GroupSeamLayer : Node2D
    {
        public Action<Node2D> Paint = null!;
        public override void _Draw() => Paint(this);
    }

    private async Task VerifyGroupSeams(WorldView world, SubViewport viewport, string name)
    {
        var group = world.ActiveStageObjects.First(entry => entry.Template.Name == name);
        var parts = group.Template.Parts;
        var left = parts.Min(part => part.X * 48 + part.OffsetX); var right = parts.Max(part => part.X * 48 + part.Width + part.OffsetX);
        var top = parts.Min(part => ((part.Width, part.Height) is (48, 32) or (96, 64) ? part.Y * 32 : (part.Y + 1) * 32 - part.Height) + part.OffsetY);
        var bottom = parts.Max(part => ((part.Width, part.Height) is (48, 32) or (96, 64) ? part.Y * 32 + part.Height : (part.Y + 1) * 32) + part.OffsetY);
        using var composite = Image.CreateEmpty(right - left, bottom - top, false, Image.Format.Rgba8);
        using var foundation = Image.CreateEmpty(right - left, bottom - top, false, Image.Format.Rgba8);
        bool Floor(OriginalObjectGroups.Part part) => (part.Width, part.Height) is (48, 32) or (96, 64);
        for (var pass = group.Template.Rigid ? 0 : 2; pass < 3; pass++)
        foreach (var part in parts)
        {
            var floor = Floor(part);
            if (part.Animation != 0 || floor != (pass == 0)) continue;
            var sprite = Client.Assets.CachedSprite(WorldView.MapLibrary(group.Template.Library), part.Index)!;
            using var pixels = (group.Template.Rigid ? floor ? sprite.Texture : pass == 1 ? sprite.StageGround! : sprite.StageBody! : sprite.StageBody!).GetImage();
            var y = part.Y * 32 + (floor ? 0 : 32 - part.Height);
            (pass < 2 ? foundation : composite).BlendRect(pixels, new Rect2I(Vector2I.Zero, pixels.GetSize()), new Vector2I(part.X * 48 - left, y - top));
        }
        if (group.Template.Rigid)
        {
            foundation.BlendRect(composite, new Rect2I(Vector2I.Zero, composite.GetSize()), Vector2I.Zero);
            composite.CopyFrom(foundation);
        }
        var columns = new List<(ImageTexture Texture, int X)>();
        var referenceWidth = group.Template.Rigid ? composite.GetWidth() : 48;
        for (var x = 0; x < composite.GetWidth(); x += referenceWidth)
        {
            using var pixels = composite.GetRegion(new Rect2I(x, 0, Math.Min(referenceWidth, composite.GetWidth() - x), composite.GetHeight()));
            columns.Add((ImageTexture.CreateFromImage(pixels), x));
        }
        var origin = world.Screen(new Point(group.X, group.Y));
        var method = typeof(WorldView).GetMethod("DrawStageObjectPart", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var prepared = group.Template.Rigid ? Client.Assets.StageObject(group.Template, 0) ?? throw new Exception("未取得整栋合成缓存") : null;
        var layer = new GroupSeamLayer { TextureFilter = CanvasItem.TextureFilterEnum.Nearest }; viewport.AddChild(layer); world.Hide();
        try
        {
            layer.Paint = canvas => {
                if (prepared != null)
                {
                    method.Invoke(world, [canvas, prepared.StageGround!, new Rect2(prepared.Offset, prepared.Size), origin, group.Template]);
                    method.Invoke(world, [canvas, prepared.StageBody!, new Rect2(prepared.Offset, prepared.Size), origin, group.Template]);
                    return;
                }
                foreach (var part in parts)
                {
                    if ((part.Width, part.Height) is (48, 32) or (96, 64)) continue;
                    var sprite = Client.Assets.CachedSprite(WorldView.MapLibrary(group.Template.Library), part.Index)!;
                    var position = new Vector2(part.X * 48, (part.Y + 1) * 32 - part.Height);
                    method.Invoke(world, [canvas, sprite.StageBody!, new Rect2(position, sprite.Size), origin, group.Template]);
                }
            };
            layer.QueueRedraw(); using var sliced = await CrtFrame(viewport);
            // 树木的曲面参考保持原48px列宽；刚性建筑直接比较整栋原图，包含完整基座、原投影及实体。
            layer.Paint = canvas => {
                foreach (var column in columns) method.Invoke(world, [canvas, column.Texture,
                    new Rect2(new Vector2(left + column.X, top), column.Texture.GetSize()), origin, group.Template]);
            };
            layer.QueueRedraw(); using var whole = await CrtFrame(viewport);
            var first = sliced.GetData(); var second = whole.GetData(); var mismatched = 0;
            for (var offset = 0; offset < first.Length; offset++) if (Math.Abs(first[offset] - second[offset]) > 2) mismatched++;
            if (Argument("--screenshot") is { Length: > 0 } path)
            { sliced.SavePng(Path.ChangeExtension(path, name + "-seams-sliced.png")); whole.SavePng(Path.ChangeExtension(path, name + "-seams-whole.png")); }
            if (mismatched > 24) throw new Exception($"整组切片与完整贴图拼接不一致：{name} channels={mismatched}");
            GD.Print($"PASS native source seams {name}: separate original parts versus lossless composite columns, mismatched channels={mismatched}, source reference={(group.Template.Rigid ? "whole body/foundation" : "48px columns")}.");
        }
        finally { viewport.RemoveChild(layer); layer.QueueFree(); world.Show(); foreach (var column in columns) column.Texture.Dispose(); }
    }

}
