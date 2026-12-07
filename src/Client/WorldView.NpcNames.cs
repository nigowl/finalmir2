using Godot;

namespace Crystal.Native;

public partial class WorldView
{
    private void DrawNpcName(CanvasItem canvas, Actor actor, Vector2 centre)
    {
        var font = ThemeDB.FallbackFont;
        void Line(string value, int size, float y, Color colour)
        {
            var at = new Vector2(centre.X - font.GetStringSize(value, fontSize: size).X / 2, centre.Y + y);
            canvas.DrawStringOutline(font, at, value, fontSize: size, size: 2, modulate: Colors.Black);
            canvas.DrawString(font, at, value, fontSize: size, modulate: colour);
        }
        Line(actor.Name, GuildNamePresentation.NameSize, -3, new Color(actor.Colour.R / 255f, actor.Colour.G / 255f, actor.Colour.B / 255f));
        Line(string.IsNullOrWhiteSpace(actor.NpcRole) ? "江湖人士" : actor.NpcRole, GuildNamePresentation.GuildSize, 10, Colors.White);
    }
}
