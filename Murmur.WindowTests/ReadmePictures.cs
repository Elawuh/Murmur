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
        Shot("look-1");

        (config.Theme, config.Layout) = ("Smoke", Murmur.Layout.Rows);
        plugin.Side.Show(SidePanel.Zone);
        Look();
        Shot("look-2");

        (config.Theme, config.Layout) = ("Paper", Murmur.Layout.Blocks);
        plugin.Side.Show(SidePanel.Pairs);
        Look();
        HoverMessage("givemefive");
        Shot("look-3");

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
        Shot("look-4");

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
}
