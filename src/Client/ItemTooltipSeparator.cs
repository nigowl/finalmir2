using Godot;

public partial class ItemTooltipSeparator : Control
{
    public bool Vertical;
    public override void _Ready()
    {
        CustomMinimumSize = Vertical ? new Vector2(3, 1) : new Vector2(1, 3);
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        var start = Vertical ? new Vector2(Size.X / 2, .5f) : new Vector2(.5f, Size.Y / 2);
        var end = Vertical ? new Vector2(start.X, Size.Y - .5f) : new Vector2(Size.X - .5f, start.Y);
        DrawLine(start, end, new Color("a6a49c") with { A = .65f }, 1);
    }
}
