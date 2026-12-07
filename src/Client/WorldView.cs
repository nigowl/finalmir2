using Client.MirObjects;
using Godot;
using Point = System.Drawing.Point;
using GColor = Godot.Color;

namespace Crystal.Native;

public partial class WorldView : Node2D
{
    public GameState State = null!;
    public ResourceCache Assets = null!;
    internal MapReader? Map;
    private int mapTicket;
    private readonly AStarGrid2D navigation = new();
    private readonly List<(SpriteImage image, Vector2 position, float opacity, Transform2D transform, bool ground)> glow = new();
    private GlowLayer glowLayer = null!;
    private CombatTextLayer combatTextLayer = null!;
    private readonly List<(Actor Actor, float Depth, bool Ground)> drawActors = new();
    public uint Selected;
    private bool loadingMap;
    public bool Loading => loadingMap || Map != null && !initialTerrainReady;
    public string LoadError { get; private set; } = "";
    public Vector2 Centre = new(480, 352);
    private Vector2 cameraPixels;
    private Vector2 renderScale = Vector2.One;
    private long frameTime;
    internal double LastDrawMilliseconds { get; private set; }

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        BuildEquipmentGlow();
        glowLayer = new GlowLayer { OwnerView = this, Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
        AddChild(glowLayer);
        BuildSpatialEffects();
        combatTextLayer = new CombatTextLayer { View = this }; AddChild(combatTextLayer);
    }

    public async Task Load(string file)
    {
        var ticket = ++mapTicket; loadingMap = true; LoadError = ""; Map = null; perspectiveMap = false; stageObjects = []; stageSurfaces.Clear(); visibleStageObjects.Clear(); ClearEffects(); ResetTerrainPrefetch();
        try
        {
            var map = await Assets.LoadMap(file);
            if (ticket != mapTicket) return;
            Map = map; perspectiveMap = StageProjection.AllowsMap(file); stageObjects = OriginalObjectGroups.Find(map);
            navigation.Region = new Rect2I(0, 0, map.Width, map.Height);
            navigation.DiagonalMode = AStarGrid2D.DiagonalModeEnum.Always;
            navigation.DefaultComputeHeuristic = AStarGrid2D.Heuristic.Octile;
            navigation.DefaultEstimateHeuristic = AStarGrid2D.Heuristic.Octile;
            navigation.Update();
            for (var x = 0; x < map.Width; x++)
            for (var y = 0; y < map.Height; y++)
                if (!Walkable(new Point(x, y))) navigation.SetPointSolid(new Vector2I(x, y));
        }
        catch (Exception error) { if (ticket == mapTicket) LoadError = error.Message; }
        finally { if (ticket == mapTicket) loadingMap = false; }
    }

    public bool Walkable(Point point) => Map != null && point.X >= 0 && point.Y >= 0 && point.X < Map.Width && point.Y < Map.Height &&
        (Map.MapCells[point.X, point.Y].BackImage & 0x20000000) == 0 && (Map.MapCells[point.X, point.Y].FrontImage & 0x8000) == 0;

    internal bool ClearShot(Point target) => State.User != null && Map != null && Functions.CanFly(State.User.Location, target, Walkable);

    public Point? NextStep(Point target, bool run = false)
    {
        return NextStep(target, run, out _);
    }

    public Point? NextStep(Point target, bool run, out Point[] route)
    {
        route = PathTo(target);
        if (route.Length <= 1) return null;
        var step = ClientMovement.StepIndex(route, run ? ClientMovement.RunDistance(State) : 1);
        return route[step];
    }

    public Point[] PathTo(Point target, bool ignoreActors = false)
    {
        if (Map == null || State.User == null || !Walkable(target)) return [];
        // Players can share a login/revive tile; keep the start open so they can walk apart.
        var occupied = ignoreActors ? [] : State.Actors.Values.Where(a => a.Id != State.User.ObjectID && a.Location != State.User.Location && a.Kind is not (ObjectType.Item or ObjectType.Spell) && !a.Dead && !a.Hidden && Walkable(a.Location)).Select(a => new Vector2I(a.Location.X, a.Location.Y)).Distinct().ToArray();
        foreach (var point in occupied) navigation.SetPointSolid(point);
        var current = State.User.Location;
        try { return navigation.GetIdPath(new Vector2I(current.X, current.Y), new Vector2I(target.X, target.Y)).Select(p => new Point(p.X, p.Y)).ToArray(); }
        finally { foreach (var point in occupied) navigation.SetPointSolid(point, false); }
    }

    internal Point? Approach(Actor target, int runDistance = 1, Point? preferred = null)
    {
        if (State.User == null) return null;
        var current = State.User.Location;
        var distance = Functions.MaxDistance(current, target.Location);
        var movingTarget = target.Action == MirAction.Walking && Environment.TickCount64 - target.MotionTime < target.MovementDuration(600) + 100;
        if (preferred is { } saved && saved != target.Location && Functions.InRange(saved, target.Location, 1) &&
            Walkable(saved))
        {
            var path = PathTo(saved);
            if (path.Length > 1 && (runDistance <= 1 || distance > runDistance + 1 || ClientMovement.StepIndex(path, runDistance) == runDistance)) return saved;
        }
        var cells = Enumerable.Range(-1, 3).SelectMany(dx => Enumerable.Range(-1, 3).Select(dy => new Point(target.Location.X + dx, target.Location.Y + dy)))
            .Where(point => point != target.Location && Walkable(point)).OrderBy(point => Functions.MaxDistance(point, current))
            .ThenBy(point => Math.Abs(point.X - current.X) + Math.Abs(point.Y - current.Y));
        Point? nearest = null, flank = null, directRun = null;
        var shortest = int.MaxValue;
        foreach (var point in cells)
        {
            if (point == current) return point;
            var route = PathTo(point);
            if (route.Length <= 1) continue;
            if (route.Length < shortest) { nearest = point; shortest = route.Length; }
            if (route.Length == 2 && Functions.DirectionFromPoint(current, point) != Functions.DirectionFromPoint(current, target.Location)) flank ??= point;
            if (runDistance > 1 && route.Length <= runDistance + 1 && ClientMovement.StepIndex(route, runDistance) == runDistance) directRun ??= point;
            // 已达到几何下限，无需继续搜索其余相邻格；近身移动目标仍保留跑步/贴侧选择。
            if ((runDistance <= 1 || distance > runDistance + 1) && shortest == Math.Max(2, distance)) break;
        }
        if (runDistance > 1 && distance <= runDistance + 1 && directRun != null) return directRun;
        // 正前方两格被步行目标占着时先贴侧面，下一步即可跑到邻格，避免同速尾随。
        return runDistance > 1 && movingTarget && distance <= runDistance + 1 ? flank ?? nearest : nearest;
    }

    public Point CellAt(Vector2 screen, bool surfaces = true)
    {
        var me = State.Me;
        if (me == null) return Point.Empty;
        if (surfaces && PerspectiveStage && ObjectVisualHeight)
        {
            // 已扶正平台的显示与选格必须共用刚性变换；只识别原图可走地表，不穿墙放宽碰撞。
            for (var i = visibleStageObjects.Count - 1; i >= 0; i--)
            {
                var (group, _, composite) = visibleStageObjects[i];
                if (composite == null) continue;
                var foot = Screen(new Point(group.X, group.Y)) + new Vector2(group.Template.FootX, group.Template.FootY);
                var candidate = CellFromPlane(RigidStageTransform(foot).AffineInverse() * screen);
                if (stageSurfaces.TryGetValue(candidate, out var surface) && ReferenceEquals(surface, group)) return candidate;
            }
        }
        return CellFromPlane(UnprojectGround(screen));
    }

    private Point CellFromPlane(Vector2 screen)
    {
        var camera = cameraPixels / new Vector2(48, 32);
        return new Point((int)Math.Floor((screen.X - Centre.X) / 48 + camera.X), (int)Math.Floor((screen.Y - Centre.Y) / 32 + camera.Y));
    }

    public Actor? ActorAt(Vector2 screen, bool skillTarget = false)
    {
        return State.Actors.Values.Where(a => !a.Hidden && a.Kind != ObjectType.Spell && a.Id != State.User?.ObjectID &&
            (!skillTarget || a.Kind is ObjectType.Player or ObjectType.Monster))
            .OrderByDescending(a => a.Kind == ObjectType.Item).ThenByDescending(a => a.Location.Y).FirstOrDefault(a =>
            {
                var p = Screen(Visual(a, frameTime));
                var pointer = StageTransform(p).AffineInverse() * screen;
                return a.Kind == ObjectType.Item ? new Rect2(p, new Vector2(48, 32)).HasPoint(pointer)
                    : new Rect2(p + new Vector2(24, 16) + new Vector2(-29, -81) * CompanionPetPresentation.Scale(a),
                        new Vector2(60, 95) * CompanionPetPresentation.Scale(a)).HasPoint(pointer);
            });
    }

    public Vector2 Screen(Point point) => Screen(new Vector2(point.X, point.Y));
    private Vector2 Screen(Vector2 point)
    {
        return SnapWorldPixel(point * new Vector2(48, 32)) - cameraPixels + Centre;
    }
    private Vector2 SnapWorldPixel(Vector2 point) => (point * renderScale).Round() / renderScale;

    public uint Hovered { get; private set; }
    internal bool ShowNpcNames = true, ShowPlayerNames = true, ShowMonsterNames, ShowItemNames;
    internal ClientPreferences? ItemPreferences;
    internal bool NameVisible(Actor actor) => actor.Kind switch
    {
        ObjectType.Player => ShowPlayerNames || actor.Id == Hovered || actor.Id == Selected,
        ObjectType.Merchant => ShowNpcNames || actor.Id == Hovered || actor.Id == Selected,
        ObjectType.Monster => ShowMonsterNames || actor.Id == Hovered || actor.Id == Selected,
        ObjectType.Item => (ItemPreferences?.ForItem(ClientPickup.Name(actor)).HasFlag(ItemActions.Display) ?? ShowItemNames) || actor.Id == Hovered || actor.Id == Selected,
        _ => actor.Id == Selected
    };
    internal void UpdateHover(Vector2 screen, bool overUi) => Hovered = overUi ? 0 : ActorAt(screen)?.Id ?? 0;
    public override void _Process(double delta)
    {
        frameTime = Environment.TickCount64;
        // 按实际屏幕像素取整，高DPI下不再每次跳一整逻辑像素；整帧仍共用同一镜头。
        renderScale = GetViewport().GetStretchTransform().Scale.Abs().Max(new Vector2(.01f, .01f));
        cameraPixels = State.Me == null ? Vector2.Zero : SnapWorldPixel(Visual(State.Me, frameTime) * new Vector2(48, 32));
        UpdateHover(PointerPosition, GetViewport().GuiGetHoveredControl() != null);
        PrefetchTerrain();
        ProcessEffects(frameTime);
        ProcessActorVisuals(frameTime);
        combatTexts.RemoveAll(text => frameTime - text.Start >= text.Duration);
        UpdateSpatialEffects();
        QueueRedraw(); equipmentGlowLayer.QueueRedraw(); glowLayer.QueueRedraw(); combatTextLayer.QueueRedraw();
    }
    public override void _Draw()
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        DrawWorld();
        LastDrawMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private void DrawWorld()
    {
        ContactShadowsDrawn = 0;
        glow.Clear();
        equipmentGlows.Clear();
        if (State.User == null) return;
        DrawRect(new Rect2(0, 0, 1024, 768), new GColor("111710"));
        if (Map == null) return;
        if (Loading)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(410, 320), "正在准备地图素材…", fontSize: 16, modulate: Colors.Wheat);
            return;
        }
        // 原客户端物件层向下多扫描 25 行，建筑锚点可能在屏外，屋顶仍伸入当前画面。
        var bounds = TerrainViewBounds();
        PrepareStageObjects(bounds);
        var fromX = bounds.FromX; var toX = bounds.ToX; var fromY = bounds.FromY;
        var now = frameTime;
        drawActors.Clear();
        foreach (var actor in State.Actors.Values)
        {
            var depth = DrawDepth(actor, now);
            if (depth >= fromY && depth < bounds.ObjectToY + 1) drawActors.Add((actor, depth, GroundActor(actor, now)));
        }
        foreach (var entry in actorVisuals.Values)
            if (entry.RemovedAt >= 0) drawActors.Add((entry.Actor, entry.Actor.Location.Y, true));
        drawActors.Sort(CompareDrawOrder);
        var actorIndex = 0;
        for (var y = fromY; y <= bounds.FloorToY; y++)
        for (var x = fromX; x <= toX; x++)
        {
            var cell = Map.MapCells[x, y]; var position = Screen(new Point(x, y));
            if (x % 2 == 0 && y % 2 == 0) DrawTile(cell.BackIndex, (cell.BackImage & 0x1FFFFFFF) - 1, position, false);
            var middle = TerrainSprite(cell, false, now, out var middleFloor);
            if (middle != null && middleFloor) DrawFloor(middle, position);
            var front = TerrainSprite(cell, true, now, out var frontFloor);
            if (front != null && frontFloor && !stageObjectParts.Contains(new Point(x, y)))
            {
                if ((cell.FrontAnimationFrame & 0x80) != 0) QueueSceneGlow(front, position + front.Offset, 1, true);
                else DrawFloor(front, position);
            }
        }
        DrawStageObjectGround();
        if (ContactShadows) DrawContactShadows(now);
        for (var y = fromY; y <= bounds.ObjectToY; y++)
        {
            while (actorIndex < drawActors.Count && (int)Math.Floor(drawActors[actorIndex].Depth) == y && drawActors[actorIndex].Ground)
                DrawSceneActor(drawActors[actorIndex++].Actor, now);
            DrawStageObjectsAtRow(y);
            for (var x = fromX; x <= toX; x++)
            {
                var cell = Map.MapCells[x, y]; var position = Screen(new Point(x, y)) + new Vector2(0, 32);
                var mid = TerrainSprite(cell, false, now, out var middleFloor);
                if (mid != null && !middleFloor) DrawFloor(mid, position - new Vector2(0, mid.Size.Y));
                var front = TerrainSprite(cell, true, now, out var frontFloor);
                if (front == null || frontFloor || stageObjectParts.Contains(new Point(x, y))) continue;
                if ((cell.FrontAnimationFrame & 0x80) != 0) QueueSceneGlow(front, position - new Vector2(0, front.Size.Y) + front.Offset, 1, true);
                else DrawFloor(front, position - new Vector2(0, front.Size.Y));
            }
            while (actorIndex < drawActors.Count && (int)Math.Floor(drawActors[actorIndex].Depth) == y) DrawSceneActor(drawActors[actorIndex++].Actor, now);
        }
        if (!SpatialPostEnabled) DrawWorldLabels(this);
        DrawSpells(now);
        DrawGuildFireworks(now);
    }

    private void DrawWorldLabels(CanvasItem canvas)
    {
        HealthBarsDrawn = 0;
        if (State.User == null || Map == null || Loading) return;
        var now = frameTime;
        foreach (var actor in State.Actors.Values)
        {
            if (actor.Hidden && actor.Id != State.User?.ObjectID) continue;
            DrawHealthBar(canvas, actor, now);
            if (!NameVisible(actor)) continue;
            var p = NameAnchor(actor, now);
            if (actor.Kind == ObjectType.Merchant) { DrawNpcName(canvas, actor, p); continue; }
            var namePosition = p - new Vector2(ThemeDB.FallbackFont.GetStringSize(actor.Name, fontSize: GuildNamePresentation.NameSize).X / 2, 0);
            if (actor.Kind is ObjectType.Player or ObjectType.Merchant or ObjectType.Monster)
                namePosition.Y += (ThemeDB.FallbackFont.GetAscent(GuildNamePresentation.NameSize) - ThemeDB.FallbackFont.GetDescent(GuildNamePresentation.NameSize)) / 2;
            canvas.DrawStringOutline(ThemeDB.FallbackFont, namePosition, actor.Name, fontSize: GuildNamePresentation.NameSize, size: 2, modulate: Colors.Black);
            canvas.DrawString(ThemeDB.FallbackFont, namePosition, actor.Name,
                fontSize: GuildNamePresentation.NameSize, modulate: new GColor(actor.Colour.R / 255f, actor.Colour.G / 255f, actor.Colour.B / 255f, actor.Colour.A / 255f));
            if (actor.Kind == ObjectType.Player && actor.GuildName.Length > 0)
            {
                var title = actor.GuildName;
                var guildPosition = new Vector2(p.X - ThemeDB.FallbackFont.GetStringSize(title, fontSize: GuildNamePresentation.GuildSize).X / 2, namePosition.Y + 12);
                canvas.DrawStringOutline(ThemeDB.FallbackFont, guildPosition, title, fontSize: GuildNamePresentation.GuildSize, size: 2, modulate: Colors.Black);
                canvas.DrawString(ThemeDB.FallbackFont, guildPosition, title, fontSize: GuildNamePresentation.GuildSize, modulate: new GColor(GuildNamePresentation.Colour(actor.GuildLevel)));
            }
        }
    }

    private static int CompareDrawOrder((Actor Actor, float Depth, bool Ground) a, (Actor Actor, float Depth, bool Ground) b)
    {
        var order = Math.Floor(a.Depth).CompareTo(Math.Floor(b.Depth));
        if (order != 0) return order;
        var left = a.Actor; var right = b.Actor;
        order = b.Ground.CompareTo(a.Ground);
        if (order != 0) return order;
        order = a.Depth.CompareTo(b.Depth);
        if (order != 0) return order;
        order = left.Location.X.CompareTo(right.Location.X);
        return order != 0 ? order : left.Id.CompareTo(right.Id);
    }

    internal float DrawDepth(Actor actor, long now)
    {
        var depth = Visual(actor, now).Y;
        // 移动动画整段使用服务端确认格排序，避免角色插值经过相邻屋顶层时被地表图短暂盖住。
        return actor.Kind == ObjectType.Player && actor.Action is MirAction.Walking or MirAction.Running ? actor.Location.Y : depth;
    }

    private static bool IsFloor(SpriteImage image) => image.Size == new Vector2(48, 32) || image.Size == new Vector2(96, 64);
    private void DrawTile(int library, int index, Vector2 position, bool offset)
    { var image = Assets.Sprite(MapLibrary(library), index); if (image != null) DrawFloor(image, position + (offset ? image.Offset : Vector2.Zero)); }

    public static string MapLibrary(int index) => MapTileLibraries.Resolve(index);

    private partial class GlowLayer : Node2D
    {
        public WorldView OwnerView = null!;
        public override void _Draw()
        {
            foreach (var (image, position, opacity, transform, ground) in OwnerView.glow)
            {
                if (OwnerView.PerspectiveStage) DrawSetTransformMatrix(transform);
                if (ground && OwnerView.PerspectiveStage)
                    OwnerView.DrawStageGround(this, image.Texture, new Rect2(position, image.Size), new Color(1, 1, 1, opacity));
                else DrawTexture(image.Texture, position, new Color(1, 1, 1, opacity));
            }
            if (OwnerView.PerspectiveStage) DrawSetTransformMatrix(Transform2D.Identity);
        }
    }
    public override void _ExitTree() { navigation.Dispose(); }
}
