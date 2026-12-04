using Godot;

namespace Crystal.Native;

public sealed class HeroHudArt : IDisposable
{
    private readonly Dictionary<(MirClass, MirGender), Texture2D> portraits = new();
    private readonly Dictionary<string, Texture2D> buttons = new();
    public Texture2D Frame { get; } = Load("portrait-frame");
    public Texture2D Panel { get; } = Load("panel-background");

    public HeroHudArt()
    {
        foreach (var job in Enum.GetValues<MirClass>())
        foreach (var gender in Enum.GetValues<MirGender>())
            portraits.Add((job, gender), Load($"{job.ToString().ToLowerInvariant()}-{gender.ToString().ToLowerInvariant()}"));
        foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
            buttons.Add(state, Load("button-" + state));
    }

    public Texture2D? Portrait(MirClass job, MirGender gender) => portraits.GetValueOrDefault((job, gender));
    public Texture2D Button(string state) => buttons[state == "hover_pressed" ? "pressed" : state];

    private static Texture2D Load(string name) => GD.Load<Texture2D>($"res://Art/HeroHud/{name}.png")
        ?? throw new InvalidDataException($"缺少英雄界面素材：{name}。");

    public void Dispose()
    {
        foreach (var texture in portraits.Values.Concat(buttons.Values).Append(Frame).Append(Panel)) texture.Dispose();
        portraits.Clear(); buttons.Clear();
    }
}
