using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Store;

namespace Murmur.UI;

// A message that isn't sent yet, as it will look once it is. Fainter and in a dashed line, so nobody takes it for sent.
public sealed partial class StreamView
{
    private (ChatMessage Message, int Stamp, int Letters, string Label)? sketched;

    private static Vector2 Inner => new(UI.Draw.Px(9), UI.Draw.Px(3));

    // The line around it is a bit outside of one without a bubble.
    private Vector2 Around => blocks[0].Flat ? new Vector2(UI.Draw.Px(6), UI.Draw.Px(3)) : Vector2.Zero;

    // How tall it gets.
    public float Sketch(ChatMessage m, float width, string label = "Preview")
    {
        if (width < UI.Draw.Px(220))
            label = "";
        var now = (m, plugin.StyleStamp, Fonts.Letters, label);
        if (now != sketched)
        {
            sketched = now;
            blocks.Clear();
            (key, lookup, fresh, dirty) = (default, true, false, true);
            AddSafely(m, false);
            foreach (var b in blocks)
                b.Time = b.Right ? label : "";
        }

        if (blocks.Count == 0)
            return 0;
        timeSpace = label.Length > 0 ? UI.Draw.Size(label, true).X + UI.Draw.Px(8) : 0;
        Measure(width - timeSpace - (Around.X * 2), Inner);
        return blocks[0].Size.Y + (Around.Y * 2);
    }

    public void DrawSketch(Vector2 at, float width)
    {
        if (blocks.Count == 0)
            return;
        var (b, around) = (blocks[0], Around);
        at = UI.Draw.Round(at + around);
        width -= around.X * 2;
        DrawBlock(b, at, width, Inner, true);
        var from = at + new Vector2(b.Right ? width - b.Size.X : 0, 0);
        var line = b.Right ? plugin.Theme.Mine(b.First.Conv, b.First.Type) : plugin.Theme.Dim;
        if (!b.Right && sketched is { Label: { Length: > 0 } label })
        {
            var beside = new Vector2(b.Size.X + around.X + UI.Draw.Px(6), b.Size.Y - Tall(b.Lines[^1]) + Rise(b.Lines[^1]));
            UI.Draw.Text(at + beside + new Vector2(0, UI.Draw.Foot() - UI.Draw.Foot(true)), plugin.Theme.Dim, label, true);
        }

        Dashes(UI.Draw.Round(from) - around, b.Size + (around * 2), Theme.Alpha(line, 0.9f));
    }

    private static void Dashes(Vector2 at, Vector2 size, uint colour)
    {
        var dl = UI.Draw.List;
        var (round, dash, thick) = (UI.Draw.Px(9), UI.Draw.Px(4), Math.Max(1, UI.Draw.Px(1)));
        (at, size) = (at + new Vector2(0.5f), size - Vector2.One);
        round = Math.Min(round, Math.Min(size.X, size.Y) / 2);
        var end = at + size;
        Side(new(at.X + round, at.Y), new(end.X - round, at.Y));
        Side(new(at.X + round, end.Y), new(end.X - round, end.Y));
        Side(new(at.X, at.Y + round), new(at.X, end.Y - round));
        Side(new(end.X, at.Y + round), new(end.X, end.Y - round));
        Corner(new(at.X + round, at.Y + round), 2);
        Corner(new(end.X - round, at.Y + round), 3);
        Corner(new(end.X - round, end.Y - round), 0);
        Corner(new(at.X + round, end.Y - round), 1);

        void Side(Vector2 a, Vector2 b)
        {
            var length = Vector2.Distance(a, b);
            // Whole dashes with a gap at both ends.
            var many = (int)MathF.Round((length - dash) / (dash * 2));
            if (many < 1)
                return;
            var step = (b - a) / ((many * 2) + 1);
            for (var i = 0; i < many; i++)
                dl.AddLine(a + (step * ((i * 2) + 1)), a + (step * ((i * 2) + 2)), colour, thick);
        }

        void Corner(Vector2 centre, int quarter)
        {
            dl.PathArcTo(centre, round, quarter * MathF.PI / 2, (quarter + 1) * MathF.PI / 2);
            dl.PathStroke(colour, ImDrawFlags.None, thick);
        }
    }
}
