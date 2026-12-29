using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Text;

namespace Murmur.UI;

public static class PluginFace
{
    // Its icon, or its first letter. False while there is no icon.
    public static bool Draw(Plugin plugin, PluginIcon from, Vector2 at, float size, float alpha = 1)
    {
        var dl = UI.Draw.List;
        var round = UI.Draw.Px(4);
        if (
            (from.Picture ?? plugin.PluginArt.Of(from.Id)) is { } file
            && plugin.EmojiArt.Get(Path.ChangeExtension(file, null), size) is { } tex
        )
        {
            dl.AddImageRounded(tex.Handle, at, at + new Vector2(size), Vector2.Zero, Vector2.One, Theme.Alpha(0xFFFFFFFF, alpha), round);
            return true;
        }

        if (from.Picture is null)
            plugin.PluginArt.Want(from.Id);
        var colour = plugin.Theme.NameColour(from.Name);
        dl.AddRectFilled(at, at + new Vector2(size), Theme.Alpha(colour, 0.22f * alpha), round);
        var letter = from.Name[..Math.Min(1, from.Name.Length)].ToUpperInvariant();
        UI.Draw.Text(at + ((new Vector2(size) - UI.Draw.Size(letter, true)) / 2), Theme.Alpha(colour, alpha), letter, true);
        return false;
    }
}
