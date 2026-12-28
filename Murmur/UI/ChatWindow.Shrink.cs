using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Murmur.UI;

public sealed partial class ChatWindow
{
    private const float ShrinkTime = 0.16f;

    // 1 is the whole window, 0 the bubble.
    private float grown = 1;
    private bool leaving,
        docked;

    // Hidden, or on its way to or from there.
    public bool Away => Tucked || leaving || grown < 1;

    private void Tuck()
    {
        CloseFind();
        Input.Rest();
        leaving = plugin.Config.Animate && CanFocus && !docked;
        if (!leaving)
            Hide();
    }

    private void Hide()
    {
        (Tucked, leaving, grown) = (true, false, 1);
        tuckedFrame = ImGui.GetFrameCount();
    }

    public void Untuck()
    {
        if (Tucked)
            grown = plugin.Config.Animate && !docked ? 0 : 1;
        (Tucked, leaving) = (false, false);
        Wake();
    }

    private void Shrink()
    {
        if (!leaving && grown >= 1)
            return;
        var step = Math.Min(0.05f, ImGui.GetIO().DeltaTime) / ShrinkTime;
        grown = Math.Clamp(grown + (leaving ? -step : step), 0, 1);
        if (grown < 1)
            Scale(1 - ((1 - grown) * (1 - grown)));
        if (leaving && grown <= 0)
            Hide();
    }

    // Changes only what was drawn, so everything inside keeps its size and place, and typing works at once.
    private unsafe void Scale(float amount)
    {
        var towards = At + new Vector2(UI.Draw.Px(17), height - UI.Draw.Px(17));
        var size = 0.1f + (0.9f * amount);
        var windows = ImGui.GetCurrentContext().Windows;
        var chat = ImGuiP.FindWindowByName(WindowName);
        if (chat.IsNull)
            return;
        for (var i = 0; i < windows.Size; i++)
        {
            var w = windows[i];
            if (!w.Active || w.RootWindow != chat.Handle)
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
