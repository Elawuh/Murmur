using System.Numerics;
using Dalamud.Interface;
using Murmur.Game;

namespace Murmur.UI;

// What someone is doing who is online: away, busy or in group pose.
public static class StatusLook
{
    public static bool Has(Presence now) => now is Presence.Away or Presence.Busy or Presence.Posing;

    public static string Called(Presence now) =>
        now switch
        {
            Presence.Posing => "In group pose",
            _ => now.ToString(),
        };

    public static uint Colour(Presence now, Theme t) =>
        now switch
        {
            Presence.Away => t.Away,
            Presence.Busy => t.Busy,
            _ => t.Posing,
        };

    public static void Draw(Presence now, Vector2 centre, float px, uint colour)
    {
        if (now == Presence.Away)
            Asleep(centre, px, colour);
        else if (Has(now))
            UI.Draw.Icon(now == Presence.Busy ? FontAwesomeIcon.MinusCircle : FontAwesomeIcon.Camera, centre, colour, px);
    }

    // Letters z, each bigger and higher than the one before: two where it is small, or they would run together. Drawn as
    // lines on whole pixels, as a font is not sharp at this size.
    public static void Asleep(Vector2 centre, float px, uint colour)
    {
        Span<float> sizes = px < UI.Draw.Px(11) ? [0.4f, 0.6f] : [0.3f, 0.4f, 0.5f];
        var (dl, gap, wide) = (UI.Draw.List, Math.Max(1, MathF.Round(px * 0.08f)), 0f);
        foreach (ref var size in sizes)
        {
            size = MathF.Round(size * px);
            wide += size + gap;
        }

        var at = UI.Draw.Round(centre + new Vector2((gap - wide) / 2, px / 2)) + new Vector2(0.5f);
        for (var i = 0; i < sizes.Length; i++)
        {
            var size = sizes[i];
            var low = at.Y - MathF.Round((px - size) * i / (sizes.Length - 1));
            dl.PathLineTo(new Vector2(at.X, low - size));
            dl.PathLineTo(new Vector2(at.X + size - 1, low - size));
            dl.PathLineTo(new Vector2(at.X, low - 1));
            dl.PathLineTo(new Vector2(at.X + size - 1, low - 1));
            dl.PathStroke(colour, Dalamud.Bindings.ImGui.ImDrawFlags.None, Math.Max(1, px * 0.1f));
            at.X += size + gap;
        }
    }
}
