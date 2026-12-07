using Godot;
using Point = System.Drawing.Point;

namespace Crystal.Native;

public partial class WorldView
{
    private readonly List<(Point Location, long Start)> guildFireworks = new();
    internal int GuildFireworkCount => guildFireworks.Count;

    private void AddGuildFirework(Point location, long now)
    {
        if (guildFireworks.Count >= 32) guildFireworks.RemoveAt(0);
        guildFireworks.Add((location, now));
    }

    private void DrawGuildFireworks(long now)
    {
        guildFireworks.RemoveAll(effect => now - effect.Start > 2600);
        foreach (var effect in guildFireworks)
        {
            BeginStage(Screen(effect.Location));
            var elapsed = (now - effect.Start) / 1000f;
            var origin = Screen(effect.Location) + new Vector2(0, -18);
            var burst = origin + new Vector2(0, -140);
            if (elapsed < .7f)
            {
                var top = origin.Lerp(burst, elapsed / .7f);
                DrawLine(top + new Vector2(0, 24), top, new Color(1, .46f, .12f, .55f), 2);
                DrawCircle(top, 2, new Color(1, .92f, .6f));
                EndStage();
                continue;
            }
            var time = elapsed - .7f;
            var fade = Math.Clamp(1 - time / 1.9f, 0, 1);
            for (var i = 0; i < 32; i++)
            {
                var angle = i * Mathf.Tau / 32;
                var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (i % 2 == 0 ? 75 : 52);
                var tip = burst + velocity * time + new Vector2(0, 26 * time * time);
                var color = i % 3 == 0 ? new Color(1, .25f, .12f, fade) : new Color(1, .8f, .32f, fade);
                DrawLine(tip - velocity * .08f, tip, color, 1.5f);
                DrawCircle(tip, 1.3f, color);
            }
            if (time < .16f) DrawCircle(burst, 8 * (1 - time / .16f), new Color(1, .9f, .55f, fade));
            EndStage();
        }
    }
}
