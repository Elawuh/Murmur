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
            UI.Draw.Icon(FontAwesomeIcon.Link, centre, px, (middle, size) => Links(middle, size / 8, lightless, playerSync));
        else if (light || player)
            UI.Draw.Icon(FontAwesomeIcon.Link, centre, light ? lightless : playerSync, px);
    }

    // Row by row, since the links wind around each other: the left one, the right one, and maybe both again.
    private static IEnumerable<(Vector4 Part, uint Colour)> Links(Vector2 middle, float unit, uint left, uint right)
    {
        for (var y = MathF.Floor(middle.Y - (unit * 4.5f)); y < middle.Y + (unit * 4.5f); y++)
        {
            var row = (y + 0.5f - middle.Y) / unit;
            var from = middle.X - (unit * 6);
            var isLeft = true;
            foreach (var x in Crossings(row).Order().Append(6))
            {
                var to = middle.X + (x * unit);
                yield return (new Vector4(from, y, to, y + 1), isLeft ? left : right);
                (from, isLeft) = (to, !isLeft);
            }
        }
    }

    private static IEnumerable<float> Crossings(float y)
    {
        for (var i = 1; i < Gap.Length; i++)
        {
            var (a, b) = (Gap[i - 1], Gap[i]);
            if (a.Y <= y != b.Y <= y)
                yield return a.X + ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y));
            if (-a.Y <= y != -b.Y <= y)
                yield return -(a.X + ((b.X - a.X) * (-y - a.Y) / (b.Y - a.Y)));
        }
    }

    public static FontAwesomeIcon Icon(PairKind kind) =>
        kind switch
        {
            PairKind.Direct => FontAwesomeIcon.User,
            PairKind.Zone => FontAwesomeIcon.MapMarkerAlt,
            _ => FontAwesomeIcon.Users,
        };
}
