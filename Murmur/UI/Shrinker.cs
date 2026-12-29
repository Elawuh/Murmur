using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Murmur.UI;

// Shrinks a window into its bubble, and back.
public sealed class Shrinker(Plugin plugin)
{
    private const float Time = 0.16f;

    // 1 is the whole window, 0 the bubble.
    private float grown = 1;

    public bool Leaving { get; private set; }

    public bool Moving => Leaving || grown < 1;

    // False when there is nothing to wait for.
    public bool Leave() => Leaving = plugin.Config.Animate;

    public void Grow(bool fromBubble)
    {
        Leaving = false;
        if (fromBubble)
            grown = plugin.Config.Animate ? 0 : 1;
    }

    // Once the window has been drawn. True when it is gone.
    public bool Step(string window, Vector2 towards)
    {
        if (!Moving)
            return false;
        var step = Math.Min(0.05f, ImGui.GetIO().DeltaTime) / Time;
        grown = Math.Clamp(grown + (Leaving ? -step : step), 0, 1);
        if (grown < 1)
            Scale(window, towards, 1 - ((1 - grown) * (1 - grown)));
        if (!Leaving || grown > 0)
            return false;
        (Leaving, grown) = (false, 1);
        return true;
    }

    public static void Fade(string window, float amount) => Change(window, Vector2.Zero, 1, amount);

    private static void Scale(string window, Vector2 towards, float amount) => Change(window, towards, 0.1f + (0.9f * amount), amount);

    // Changes only what was drawn, so everything inside keeps its size and place, and typing works at once.
    private static unsafe void Change(string window, Vector2 towards, float size, float amount)
    {
        var windows = ImGui.GetCurrentContext().Windows;
        var root = ImGuiP.FindWindowByName(window);
        if (root.IsNull)
            return;
        for (var i = 0; i < windows.Size; i++)
        {
            var w = windows[i];
            if (!w.Active || w.RootWindow != root.Handle)
                continue;
            var list = w.DrawList;
            for (var v = 0; v < list.VtxBuffer.Size; v++)
            {
                ref var point = ref list.VtxBuffer.Data[v];
                point.Pos = towards + ((point.Pos - towards) * size);
                point.Col = (point.Col & 0xFFFFFF) | ((uint)((point.Col >> 24) * amount) << 24);
            }

            for (var c = 0; c < list.CmdBuffer.Size; c++)
            {
                ref var clip = ref list.CmdBuffer.Data[c].ClipRect;
                var from = towards + ((new Vector2(clip.X, clip.Y) - towards) * size);
                var to = towards + ((new Vector2(clip.Z, clip.W) - towards) * size);
                clip = new Vector4(from, to.X, to.Y);
            }
        }
    }
}
