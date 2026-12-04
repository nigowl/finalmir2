using Godot;

namespace Crystal.Native;

public partial class HeroPortraitButton : Button
{
    public Texture2D? Portrait { get; set; }
    public Texture2D? FrameSource { get; set; }
    public string ClassName { get; set; } = "";
    public int Level { get; set; }
    public HeroSpawnState SpawnState { get; set; }
    public int Health { get; set; }
    public int MaximumHealth { get; set; }
    public int Mana { get; set; }
    public int MaximumMana { get; set; }
    internal string LevelText => $"{Level}级";
    internal Texture2D? RimTexture => FrameSource;
    internal Texture2D? FaceTexture => Portrait;
    internal bool PortraitReady => Portrait != null;
    private Vector2 Centre => Size / 2;

    public override void _Ready()
    {
        Flat = true; FocusMode = FocusModeEnum.None; TextureFilter = TextureFilterEnum.Linear;
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            AddThemeStyleboxOverride(state, new StyleBoxEmpty());
    }

    public override void _Process(double delta) { if (IsVisibleInTree()) QueueRedraw(); }
    public override bool _HasPoint(Vector2 point) => point.DistanceSquaredTo(Centre) <= 40 * 40;

    public override void _Draw()
    {
        if (Portrait == null) return;
        var centre = Centre; var highlighted = IsHovered() || IsPressed();
        DrawCircle(centre + Vector2.Down, 40, new Color("140e08d9"));
        DrawCircle(centre, 39, new Color("46331a"));
        DrawTextureRect(Portrait, new Rect2(centre - Vector2.One * 30, Vector2.One * 60), false,
            SpawnState == HeroSpawnState.Summoned ? Colors.White : new Color(.64f, .64f, .64f));
        DrawVitalRing(Health, MaximumHealth, true, new Color("b02824"), new Color("df7460"));
        DrawVitalRing(Mana, MaximumMana, false, new Color("306bb8"), new Color("7195b6"));
        if (FrameSource != null) DrawTextureRect(FrameSource, new Rect2(centre - Vector2.One * 44, Vector2.One * 88), false, highlighted ? new Color(1.1f, 1.1f, 1.1f) : Colors.White);
        DrawArc(centre, 30.5f, 0, Mathf.Tau, 96, new Color("806137"), 1, true);
        var font = ThemeDB.FallbackFont;
        DrawString(font, new Vector2(6, 84), LevelText, fontSize: ClientUi.Micro, modulate: new Color("f0dba7"));
        DrawString(font, new Vector2(Size.X - 6 - font.GetStringSize(ClassName, fontSize: ClientUi.Micro).X, 84), ClassName,
            fontSize: ClientUi.Micro, modulate: new Color("f0dba7"));
    }

    private void DrawVitalRing(int value, int maximum, bool left, Color colour, Color highlight)
    {
        const float gap = .10f, radius = 33;
        var start = left ? Mathf.Pi / 2 + gap : -Mathf.Pi / 2 + gap;
        var sweep = Mathf.Pi - 2 * gap;
        DrawArc(Centre, radius, start, start + sweep, 64, colour.Darkened(.83f), 4, true);
        var fraction = maximum > 0 ? Math.Clamp((double)value / maximum, 0, 1) : 0;
        if (fraction <= 0) return;
        // 两侧都从底部蓄满，生命与魔法的缺口随真实剩余比例从顶部扩大。
        var from = left ? start : start + sweep * (1 - (float)fraction);
        var to = left ? start + sweep * (float)fraction : start + sweep;
        DrawArc(Centre, radius, from, to, 64, colour, 3.5f, true);
        DrawArc(Centre, radius - 1, from, to, 64, highlight, 1, true);
    }

}
