using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public static class SyncLook
{
    public const FontAwesomeIcon Finder = FontAwesomeIcon.Lightbulb;

    public static FontAwesomeIcon Icon(PairParts part) =>
        part switch
        {
            PairParts.Animations => FontAwesomeIcon.Running,
            PairParts.Vfx => FontAwesomeIcon.Fire,
            _ => FontAwesomeIcon.VolumeUp,
        };

    public static void Part(PairParts part, bool off, Vector2 centre, float px, uint colour)
    {
        UI.Draw.Icon(Icon(part), centre, colour, px);
        if (!off)
            return;
        var arm = new Vector2(px, px) * 0.6f;
        ImGui.GetWindowDrawList().AddLine(centre - arm, centre + arm, colour, UI.Draw.Px(1.5f));
    }

    // The gap between the two links of the chain icon, from its middle upwards, in eighths of the icon's size. The other
    // half is the same upside down.
    private static readonly Vector2[] Gap =
    [
        new(0, 0),
        new(0.1f, -0.45f),
        new(0, -0.9f),
        new(-0.15f, -1.15f),
        new(-0.7f, -1.42f),
        new(-1.2f, -1.38f),
        new(-1.5f, -1),
        new(-1.72f, 0.4f),
        new(-1.5f, 1.4f),
        new(-1.1f, 2),
        new(-0.75f, 2.55f),
        new(-0.5f, 5),
    ];

    // A chain in the plugin's colour. For people paired in both, each link has one.
    public static void Draw(string by, Vector2 centre, float px, uint lightless, uint playerSync)
    {
        var (light, player) = (by.Contains(SyncInside.Lightless), by.Contains(SyncInside.PlayerSync));
        px *= 1.15f;
        if (light && player)
            UI.Draw.Icon(FontAwesomeIcon.Link, centre, px, Links, lightless, playerSync);
        else if (light || player)
            UI.Draw.Icon(FontAwesomeIcon.Link, centre, light ? lightless : playerSync, px);
    }

    // Row by row, since the links wind around each other: the left one, the right one, and maybe both again.
    private static List<(Vector4 Part, bool First)> Links(Vector2 middle, float size)
    {
        var unit = size / 8;
        Span<float> at = stackalloc float[Gap.Length * 2];
        links.Clear();
        for (var y = MathF.Floor(middle.Y - (unit * 4.5f)); y < middle.Y + (unit * 4.5f); y++)
        {
            var row = (y + 0.5f - middle.Y) / unit;
            var from = middle.X - (unit * 6);
            var isLeft = true;
            var crossings = at[..Crossings(row, at)];
            crossings.Sort();
            for (var i = 0; i <= crossings.Length; i++)
            {
                var x = i < crossings.Length ? crossings[i] : 6;
                var to = middle.X + (x * unit);
                links.Add((new Vector4(from, y, to, y + 1), isLeft));
                (from, isLeft) = (to, !isLeft);
            }
        }

        return links;
    }

    private static readonly List<(Vector4, bool)> links = [];

    private static int Crossings(float y, Span<float> at)
    {
        var n = 0;
        for (var i = 1; i < Gap.Length; i++)
        {
            var (a, b) = (Gap[i - 1], Gap[i]);
            if (a.Y <= y != b.Y <= y)
                at[n++] = a.X + ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y));
            if (-a.Y <= y != -b.Y <= y)
                at[n++] = -(a.X + ((b.X - a.X) * (-y - a.Y) / (b.Y - a.Y)));
        }

        return n;
    }

    public static FontAwesomeIcon Icon(PairKind kind) =>
        kind switch
        {
            PairKind.Direct => FontAwesomeIcon.User,
            PairKind.Zone => FontAwesomeIcon.MapMarkerAlt,
            _ => FontAwesomeIcon.Users,
        };
}
