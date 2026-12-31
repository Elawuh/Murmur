using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;

namespace Murmur.UI;

public sealed partial class StreamView
{
    private const int KeepEvery = 10;
    private readonly HashSet<ImTextureID> letters = [];
    private ImTextureID? sheet;
    private Func<ImTextureID, bool>? known;

    // Once a frame: what the fonts use may have been replaced since the last one.
    private void StartDrawing()
    {
        known ??= t => letters.Contains(t) || plugin.EmojiArt.Owns(t) || t == Sheet();
        sheet = null;
        letters.Clear();
        Know(ImGui.GetFont());
        // The icons are in the same ones as the small text.
        if (plugin.Fonts.Small.Available)
            using (plugin.Fonts.Small.Push())
                Know(ImGui.GetFont());
    }

    private void Know(ImFontPtr font)
    {
        ref var textures = ref font.ContainerAtlas.Textures;
        for (var i = 0; i < textures.Size; i++)
            letters.Add(textures[i].TexID);
    }

    // Asking for it also keeps it loaded.
    private ImTextureID Sheet() => sheet ??= plugin.EmojiArt.Sheet()?.Handle ?? ImTextureID.Null;

    // False when it was placed from before, which only happens while the mouse is somewhere else.
    private unsafe bool DrawText(Block b, Line l, ImDrawListPtr dl, SeStringDrawParams style, out SeStringDrawResult r)
    {
        r = default;
        var frame = ImGui.GetFrameCount();
        var at = ImGui.GetCursorScreenPos();
        var (mouse, edge) = (ImGui.GetMousePos(), new Vector2(UI.Draw.Px(4)));
        var end = at + new Vector2(style.WrapWidth ?? l.Size.X, l.Size.Y);
        var over = mouse.X >= at.X - edge.X && mouse.Y >= at.Y - edge.Y && mouse.X < end.X + edge.X && mouse.Y < end.Y + edge.Y;
        if (over || (l.TouchedAt >= frame - 1 && ImGui.IsAnyItemActive()))
            l.TouchedAt = frame;
        var still = l.TouchedAt != frame && !Drawn.Off && !Names.Mask.On && chosen is null && l.Born == 0;
        var look = new Drawn.Look(
            (nint)ImGui.GetFont().Handle,
            Fonts.Changes,
            ImGui.GetFontSize(),
            style.WrapWidth ?? 0,
            style.Color ?? 0,
            style.Opacity ?? 1,
            style.ThemeIndex ?? 0,
            style.LineHeight ?? 0
        );
        if (still && l.Kept is { } kept && kept.Fits(look, at, known!))
        {
            kept.Put(dl, at);
            return false;
        }

        var (corners, order, misses) = (dl.VtxBuffer.Size, dl.IdxBuffer.Size, plugin.EmojiArt.Misses);
        r = ImGuiHelpers.SeStringWrapped(
            l.Bytes,
            style,
            new ImGuiId("m"),
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight
        );
        // Letters outside the list aren't drawn, so it has to be all in view.
        var (from, to) = (dl.GetClipRectMin(), dl.GetClipRectMax());
        if (still && frame - l.KeptAt > KeepEvery && at.Y >= from.Y + 1 && end.Y <= to.Y - 1 && plugin.EmojiArt.Misses == misses)
        {
            l.KeptAt = frame;
            l.Kept = Drawn.Take(dl, corners, order, look, at, known!);
            // The game's icons are left out while they load.
            if (l.Icons && l.Kept?.Uses(Sheet()) != true)
                l.Kept = null;
            b.Kept |= l.Kept is not null;
        }
        return true;
    }
}
