using Client.MirObjects;
using Crystal.Native;
using Godot;

public partial class Main
{
    private readonly Dictionary<Input.CursorShape, ImageTexture> gameCursors = new();
    private bool repairCursor;

    private void BuildGameCursors()
    {
        if (DisplayServer.GetName() == "headless") return;
        Add("Cursor_Default.CUR", Input.CursorShape.Arrow);
        Add("Cursor_Default.CUR", Input.CursorShape.PointingHand);
        Add("Cursor_Default.CUR", Input.CursorShape.Cross);
        Add("Cursor_Upgrade.CUR", Input.CursorShape.CanDrop);
        Add("Cursor_Normal_Atk.CUR", Input.CursorShape.Drag);
        Add("Cursor_Compulsion_Atk.CUR", Input.CursorShape.Forbidden);
        Add("Cursor_Npc.cur", Input.CursorShape.Help);
        Add("Cursor_TextPrompt.CUR", Input.CursorShape.Ibeam);
        void Add(string name, Input.CursorShape shape)
        {
            try
            {
                if (Assets.StartupCursor(name) is not { } cursor) return;
                using var image = Image.CreateFromData(cursor.Width, cursor.Height, false, Image.Format.Rgba8, cursor.Pixels);
                var hotspot = new Vector2(cursor.HotspotX, cursor.HotspotY);
                if (shape == Input.CursorShape.PointingHand) image.AdjustBcs(1.12f, 1, 1);
                if (shape == Input.CursorShape.Cross)
                { DrawAppraisalLens(image); hotspot = new Vector2(11, 11); }
                image.Resize(24, 24, Image.Interpolation.Lanczos); hotspot = (hotspot * .75f).Round();
                var texture = ImageTexture.CreateFromImage(image); gameCursors.Add(shape, texture);
                Input.SetCustomMouseCursor(texture, shape, hotspot);
            }
            catch (InvalidDataException error) { GD.PrintErr("原版光标不可用：" + error.Message); }
        }
    }

    private static void DrawAppraisalLens(Image image)
    {
        if (image.GetWidth() < 32 || image.GetHeight() < 32) return;
        // 鉴定只显示独立放大镜，点击点位于镜片中央。
        image.Fill(Colors.Transparent);
        for (var y = 0; y < 32; y++)
        for (var x = 0; x < 32; x++)
        {
            var distance = (x - 11) * (x - 11) + (y - 11) * (y - 11);
            var handle = x is >= 18 and <= 29 && y is >= 18 and <= 29 && Math.Abs(x - y) <= 2;
            if (handle) image.SetPixel(x, y, new Color(Math.Abs(x - y) == 2 ? "503b23" : x <= y ? "e4c67d" : "ad8242"));
            else if (distance is >= 81 and <= 121) image.SetPixel(x, y, new Color(distance > 100 ? "503b23" : x + y < 22 ? "f4dfa1" : "ad8242"));
            else if (distance < 81) image.SetPixel(x, y, new Color(x is >= 6 and <= 9 && y is >= 5 and <= 6 ? "d8e9ef" : "3d5366e8"));
        }
    }

    private void ReleaseGameCursors()
    {
        foreach (var (shape, texture) in gameCursors)
        { Input.SetCustomMouseCursor(null, shape); texture.Dispose(); }
        gameCursors.Clear();
    }

    private void UpdateGameCursor()
    {
        if (game == null || inventory == null) return;
        var repair = scene == "game" && (npc.Visible || ItemServiceOpen) && shopMode is PanelType.Repair or PanelType.SpecialRepair;
        if (repair != repairCursor && selectingAppraisalScroll == 0)
        {
            repairCursor = repair;
            foreach (var (button, _) in inventorySlots) button.MouseDefaultCursorShape = repair ? CursorShape.CanDrop : CursorShape.Arrow;
        }
        if (selectingAppraisalScroll != 0) return;
        var shape = Input.CursorShape.Arrow;
        if (scene == "game" && World.Map != null && GetViewport().GuiGetHoveredControl() == null)
        {
            var target = State.Actors.GetValueOrDefault(World.Hovered);
            if (target?.Kind == ObjectType.Merchant) shape = Input.CursorShape.Help;
            else if (target?.Kind is ObjectType.Monster or ObjectType.Player) shape = Input.CursorShape.Drag;
            else if (target?.Kind == ObjectType.Item) shape = Input.CursorShape.PointingHand;
        }
        Input.SetDefaultCursorShape(shape);
    }
}
