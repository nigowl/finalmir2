using Godot;
using Point = System.Drawing.Point;

namespace Crystal.Native;

public partial class GameMiniMap : Control
{
    private const int Border = FloatingStyle.GameBorder, HeaderHeight = 22, FooterHeight = 20;
    public ResourceCache Assets = null!;
    public GameState State = null!;
    private ImageTexture? texture;
    private string file = "", assetVersion = "", revision = "", error = "";
    private int generation, width, height, collapsedIndex = -1;
    private bool loading;
    private double refresh;
    private Label caption = null!;
    internal string Revision => revision;
    internal string Error => error;
    public bool Expanded { get; private set; }
    public IReadOnlyList<Point> Route = [];
    public event Action<Point>? DestinationSelected;
    public event Action<Point>? TeleportRequested;
    public event Action<int>? MapInfoRequested;
    internal IEnumerable<ClientMovementInfo> Connections => State.Map != null && State.MapDetails.TryGetValue(State.Map.MapIndex, out var info)
        ? info.Movements.Where(exit => exit.Location.X >= 0 && exit.Location.Y >= 0 && exit.Location.X < width && exit.Location.Y < height) : [];
    internal Vector2 Project(Point point) => ImageRect.Position + new Vector2((point.X + .5f) / width, (point.Y + .5f) / height) * ImageRect.Size;
    internal ClientMovementInfo? ConnectionAt(Vector2 point) => Connections.OrderBy(exit => Project(exit.Location).DistanceSquaredTo(point))
        .FirstOrDefault(exit => Project(exit.Location).DistanceTo(point) <= (Expanded ? 9 : 6));
    private Vector2 Padding => new(Border * 2, Border * 2 + (Expanded ? HeaderHeight + FooterHeight : 0));
    private Rect2 CloseRect => new(Size.X - Border - 22, Border, 22, HeaderHeight);
    public override void _Ready()
    {
        caption = new Label { Name = "MapCaption", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ClipText = true, MouseFilter = MouseFilterEnum.Ignore };
        caption.AddThemeColorOverride("font_color", Colors.Wheat); AddChild(caption);
        Layout();
    }
    internal Rect2 ImageRect
    {
        get
        {
            if (texture == null) return new Rect2();
            var top = Border + (Expanded ? HeaderHeight : 0);
            var available = Size - Padding;
            var size = texture.GetSize() * Math.Min(available.X / texture.GetWidth(), available.Y / texture.GetHeight());
            return new Rect2(new Vector2((Size.X - size.X) / 2, top + (available.Y - size.Y) / 2), size);
        }
    }

    public void SetExpanded(bool expanded)
    {
        if (expanded && !Expanded) collapsedIndex = GetIndex();
        Expanded = expanded;
        Layout();
        MouseFilter = MouseFilterEnum.Stop;
        if (expanded) MoveToFront();
        else if (collapsedIndex >= 0) GetParent().MoveChild(this, collapsedIndex);
        QueueRedraw();
    }

    private void Layout()
    {
        var imageSize = texture?.GetSize() ?? new Vector2(3, 2);
        var padding = Padding;
        var available = (Expanded ? new Vector2(820, 560) : new Vector2(180, 140)) - padding;
        Size = imageSize * Math.Min(available.X / imageSize.X, available.Y / imageSize.Y) + padding;
        Position = Expanded ? (new Vector2(1024, 616) - Size) / 2 : new Vector2(1016 - Size.X, 8);
        if (caption == null) return;
        caption.Visible = Expanded;
        caption.HorizontalAlignment = Expanded ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        caption.Position = new Vector2(Border + 8, Border);
        caption.Size = new Vector2(CloseRect.Position.X - caption.Position.X - 4, HeaderHeight);
    }

    internal Point? CellAt(Vector2 local)
    {
        var rect = ImageRect;
        if (texture == null || !rect.HasPoint(local)) return null;
        var fraction = (local - rect.Position) / rect.Size;
        return new Point(Math.Clamp((int)(fraction.X * width), 0, width - 1), Math.Clamp((int)(fraction.Y * height), 0, height - 1));
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true } mouse || mouse.ButtonIndex is not (MouseButton.Left or MouseButton.Right)) return;
        AcceptEvent();
        if (!Expanded) { if (mouse.ButtonIndex == MouseButton.Left) SetExpanded(true); return; }
        if (mouse.ButtonIndex == MouseButton.Right)
        {
            if (CellAt(mouse.Position) is { } destination) TeleportRequested?.Invoke(destination);
            return;
        }
        var point = CloseRect.HasPoint(mouse.Position) ? null : ConnectionAt(mouse.Position)?.Location ?? CellAt(mouse.Position);
        SetExpanded(false);
        if (point.HasValue) DestinationSelected?.Invoke(point.Value);
    }

    public override void _Process(double delta)
    {
        if (State.RequestMapDetails()) MapInfoRequested?.Invoke(State.Map!.MapIndex);
        var hovered = texture == null ? null : ConnectionAt(GetLocalMousePosition());
        TooltipText = hovered == null ? "黄色为当前位置 · 青色菱形为出入口 · M 放大后点击寻路" :
            $"出入口 → {hovered.Title}（{hovered.Location.X},{hovered.Location.Y}）\n放大地图后点击此标记寻路";
        caption.Text = $"{State.Map?.Title} [{State.Map?.FileName}] · 左键寻路 / 右键传送（需权限） · M / Esc 关闭";
        var name = State.Map?.FileName ?? "";
        if (name != file || assetVersion != Assets.Version)
        {
            generation++; file = name; assetVersion = Assets.Version; revision = error = "";
            texture?.Dispose(); texture = null; loading = false; refresh = 0; Layout();
        }
        refresh -= delta;
        if (Assets.Ready && file.Length > 0 && !loading && refresh <= 0)
        { refresh = 5; _ = Refresh(file, generation); }
        QueueRedraw();
    }
    private async Task Refresh(string name, int ticket)
    {
        loading = true;
        try
        {
            var info = await Assets.ThumbnailInfo(name);
            if (ticket != generation || !IsInsideTree()) return;
            if (info.Revision == revision) { error = ""; return; }
            var bytes = await Assets.Thumbnail(name, info.Revision);
            if (ticket != generation || !IsInsideTree()) return;
            using var image = new Image();
            if (image.LoadPngFromBuffer(bytes) != Godot.Error.Ok || image.GetWidth() > 1024 || image.GetHeight() > 1024)
                throw new InvalidDataException("地图缩略图无效。");
            var replacement = ImageTexture.CreateFromImage(image);
            texture?.Dispose(); texture = replacement;
            revision = info.Revision; width = info.Width; height = info.Height; error = ""; TooltipText = "黄色标记为当前位置 · M 放大地图后点击寻路";
            Layout();
        }
        catch (Exception e)
        {
            if (ticket == generation && IsInsideTree()) { error = e.Message; TooltipText = "小地图加载失败，将自动重试：" + error; GD.PrintErr(TooltipText); }
        }
        finally { if (ticket == generation) loading = false; }
    }
    public override void _Draw()
    {
        var style = Expanded ? "GameExpandedMap" : "GameMiniMap";
        if (HasThemeStylebox("panel", style)) GetThemeStylebox("panel", style).Draw(GetCanvasItem(), new Rect2(Vector2.Zero, Size));
        if (texture == null) DrawRect(new Rect2(new Vector2(Border, Border), Size - new Vector2(Border * 2, Border * 2)), new Color("17130f") with { A = Expanded ? 1 : .8f });
        if (texture != null)
        {
            var rect = ImageRect;
            // 小地图只合成一次半透明地图，不在其下重复铺底而抵消透明度。
            DrawTextureRect(texture, rect, false, Colors.White with { A = Expanded ? 1 : .8f });
            DrawRoute(rect);
            foreach (var exit in Connections)
            {
                var center = Project(exit.Location); var radius = Expanded ? 5 : 3;
                var diamond = new[] { center + new Vector2(0, -radius), center + new Vector2(radius, 0), center + new Vector2(0, radius), center + new Vector2(-radius, 0), center + new Vector2(0, -radius) };
                DrawCircle(center, radius + 2, new Color("151d22"));
                DrawPolyline(diamond, new Color("65f0dc"), 1.5f, true);
            }
            if (State.User != null && width > 0 && height > 0)
            {
                var point = State.User.Location;
                DrawCircle(rect.Position + new Vector2((point.X + .5f) / width * rect.Size.X, (point.Y + .5f) / height * rect.Size.Y), 3, Colors.Yellow);
            }
        }
        if (Expanded)
        {
            var line = new Color("68583b");
            DrawLine(new Vector2(Border, Border + HeaderHeight - .5f), new Vector2(Size.X - Border, Border + HeaderHeight - .5f), line);
            DrawLine(new Vector2(Border, Size.Y - Border - FooterHeight + .5f), new Vector2(Size.X - Border, Size.Y - Border - FooterHeight + .5f), line);
        }
        if (Expanded)
        {
            var close = Assets.Sprite("Prguse2", 360);
            if (close != null) DrawTexture(close.Texture, CloseRect.Position + new Vector2(2, 1));
            var point = CellAt(GetLocalMousePosition());
            var exit = texture == null ? null : ConnectionAt(GetLocalMousePosition());
            var text = error.Length > 0 ? "地图加载失败，将自动重试" : texture == null ? "地图加载中…" : exit != null ? $"出入口 → {exit.Title}（{exit.Location.X},{exit.Location.Y}） · 点击寻路" : point.HasValue ? $"目标坐标 {point.Value.X},{point.Value.Y} · 青色菱形为出入口" : "黄色为当前位置 · 青色菱形为出入口";
            DrawString(GetThemeDefaultFont(), new Vector2(Border + 8, Size.Y - Border - 5), text, fontSize: 12, modulate: Colors.Wheat);
        }
    }

    private void DrawRoute(Rect2 rect)
    {
        if (Route.Count < 2 || State.User == null || width <= 0 || height <= 0) return;
        var start = 0;
        for (var i = 0; i < Route.Count; i++) if (Route[i] == State.User.Location) { start = i; break; }
        var points = new List<Vector2>();
        for (var i = start; i < Route.Count; i++)
        {
            if (i > start && i < Route.Count - 1 && Functions.DirectionFromPoint(Route[i - 1], Route[i]) == Functions.DirectionFromPoint(Route[i], Route[i + 1])) continue;
            points.Add(rect.Position + new Vector2((Route[i].X + .5f) / width, (Route[i].Y + .5f) / height) * rect.Size);
        }
        if (points.Count > 1) DrawPolyline(points.ToArray(), Colors.DeepSkyBlue, Expanded ? 2 : 1.5f, true);
        var target = Route[^1];
        DrawCircle(rect.Position + new Vector2((target.X + .5f) / width, (target.Y + .5f) / height) * rect.Size, Expanded ? 4 : 2, Colors.DeepSkyBlue);
    }
    public override void _ExitTree() { generation++; texture?.Dispose(); texture = null; }
}
