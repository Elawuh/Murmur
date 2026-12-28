using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // One picture for each look in docs/overview.png.
    private void TakeReadme()
    {
        var (config, here) = (plugin.Config, plugin.HomeWorld);
        plugin.Neighbours.Read = () =>
            [
                new Neighbours.Person("Hale Winter", here, 2.4f),
                new Neighbours.Person("Juno Farrow", here, 5.1f),
                new Neighbours.Person("Sela Marsh", here, 8.7f),
                new Neighbours.Person("Corin Bly", here, 12.3f),
                new Neighbours.Person("Miri Ashdown", here, 19.6f),
            ];
        Arrange();
        HoverMessage("givemefive");
        Shot("look-1", Hills(0x2b1f4a, 0xe58a7b, 0xffd9a8, 0x3a1f45));

        (config.Theme, config.Layout) = ("Smoke", Murmur.Layout.Rows);
        plugin.Side.Show(SidePanel.Zone);
        Look();
        Shot("look-2", Hills(0x0b1026, 0x3d4a78, 0xdfe6ff, 0x0d1020));

        (config.Theme, config.Layout) = ("Paper", Murmur.Layout.Blocks);
        plugin.Side.Show(SidePanel.Pairs);
        Look();
        HoverMessage("givemefive");
        Shot("look-3", Hills(0x9cc8ee, 0xfbe3d6, 0xffffff, 0x8fa9c9));

        config.MyTheme = new()
        {
            Bg = Colour(0x10262b),
            Side = Colour(0x0a1a1e),
            Raise = Colour(0x1f434a),
            Ink = Colour(0xeaf8f8),
            Dim = Colour(0x9cc0c3),
            Accent = Colour(0xffc46b),
        };
        (config.Theme, config.BlockColours) = (Theme.OwnName, true);
        config.PeopleLooks[$"Juno Farrow@{here}"] = new NameLook { Gradient = true, To = Colour(0xff5fa2) };
        config.PeopleLooks[$"Miri Ashdown@{here}"] = new NameLook { Glow = true, GlowColour = Colour(0xb04cff) };
        config.PeopleLooks[$"Corin Bly@{here}"] = new NameLook { Gradient = true, To = Colour(0x5fd8ff) };
        plugin.Side.Show(SidePanel.Zone);
        Look();
        Shot("look-4", Hills(0x07232e, 0x2f9c8f, 0xc9ffe0, 0x06222a));

        static uint Colour(uint rgb) => 0xff000000 | ((rgb & 0xff) << 16) | (rgb & 0xff00) | (rgb >> 16);

        void Look()
        {
            ImGui.GetIO().AddMousePosEvent(620, 100);
            plugin.Restyle();
            plugin.Save();
            Frames(60);
        }

        void HoverMessage(string words)
        {
            if (Paint.Find(words) is { } at)
                ImGui.GetIO().AddMousePosEvent(at.X + 20, at.Y + 8);
            Frames(8);
        }
    }

    // A sky with a low sun and three rows of hills, each darker than the one behind it.
    private static Func<float, float, Vector3> Hills(uint top, uint low, uint sun, uint near)
    {
        var (above, below, light, front) = (Rgb(top), Rgb(low), Rgb(sun), Rgb(near));
        return (x, y) =>
        {
            var colour = Vector3.Lerp(above, below, Math.Clamp(y / (H * 0.72f), 0, 1));
            var far = Vector2.Distance(new Vector2(x, y), new Vector2(W * 0.55f, H * 0.2f));
            colour = Vector3.Lerp(colour, light, 0.55f * MathF.Exp(-far * far / (2 * 120 * 120)));
            colour = Vector3.Lerp(colour, light, 0.9f * Math.Clamp(34 - far, 0, 1));
            for (var row = 0; row < 3; row++)
            {
                var edge =
                    (H * (0.5f + (0.16f * row)))
                    + (34 * MathF.Sin((x / (150f - (20 * row))) + (row * 2.1f)))
                    + (13 * MathF.Sin((x / 57f) + (row * 1.3f)));
                colour = Vector3.Lerp(colour, Vector3.Lerp(below, front, 0.4f + (0.28f * row)), Math.Clamp(y - edge, 0, 1));
            }
            return colour;
        };

        static Vector3 Rgb(uint c) => new Vector3((c >> 16) & 0xff, (c >> 8) & 0xff, c & 0xff) / 255;
    }
}
