using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;

namespace Murmur.UI;

// Keeps popouts from getting lost under other windows. None of this takes the keyboard from what has it.
public sealed unsafe class Layers(Plugin plugin)
{
    private readonly HashSet<PanelWindow> wanted = [];
    private uint focused;
    private bool together;

    public void Raise(PanelWindow w) => wanted.Add(w);

    public void Update(IReadOnlyCollection<PanelWindow> popouts)
    {
        var g = ImGui.GetCurrentContext();
        var now = g.NavWindow.IsNull ? 0 : g.NavWindow.RootWindow.ID;
        if (now != focused)
        {
            focused = now;
            together |= now != 0 && (now == plugin.Window.Key || popouts.Any(p => p.Glued && p.Key == now));
        }

        // Anything brought forward now would cover the menu that is open.
        if (g.OpenPopupStack.Size > 0)
            return;
        // A window that jumps under the mouse would swallow the click.
        if ((together || wanted.Count > 0) && !ImGui.IsAnyMouseDown())
        {
            if (together || wanted.Any(w => w.Glued))
            {
                Front(plugin.Window.Key);
                foreach (var p in popouts.Where(p => p.Glued))
                    Front(p.Key);
                Front(plugin.Side.Key);
            }

            foreach (var p in popouts.Where(p => !p.Glued && !p.Joined && (wanted.Contains(p) || (together && !UnderMouse(p)))))
                Front(p.Key);
            together = false;
            wanted.Clear();
        }

        RaiseRing(g);
        KeepUp(g, popouts.Where(p => p is { OnTop: true, Joined: false } && p.DrawConditions()).Select(p => p.Key).ToHashSet());
    }

    // Cherry Pie opens its ring at the mouse without bringing it forward, so it would be under the window you used last.
    private static void RaiseRing(ImGuiContextPtr g)
    {
        var rings = new List<uint>();
        var covered = false;
        for (var i = 0; i < g.Windows.Size; i++)
        {
            var w = g.Windows[i];
            if (!w.WasActive || (w.Flags & (ImGuiWindowFlags.ChildWindow | ImGuiWindowFlags.Tooltip)) != 0)
                continue;
            if (
                (w.Flags & ImGuiWindowFlags.NoFocusOnAppearing) != 0
                && MemoryMarshal.CreateReadOnlySpanFromNullTerminated(w.Name).StartsWith("CherryPie_"u8)
            )
                rings.Add(w.ID);
            else if (rings.Count > 0)
                covered = true;
        }

        if (covered)
            rings.ForEach(Front);
    }

    private static bool UnderMouse(PanelWindow p)
    {
        var from = ImGui.GetMousePos() - p.At;
        return from is { X: >= 0, Y: >= 0 } && from.X < p.DrawnSize.X && from.Y < p.DrawnSize.Y;
    }

    // In the order they already have, so they don't keep changing places.
    private static void KeepUp(ImGuiContextPtr g, HashSet<uint> keys)
    {
        if (keys.Count == 0)
            return;
        var found = new List<uint>();
        var covered = false;
        for (var i = g.Windows.Size - 1; i >= 0 && found.Count < keys.Count; i--)
        {
            var w = g.Windows[i];
            if (keys.Contains(w.ID))
                found.Add(w.ID);
            else if (found.Count < keys.Count && w.WasActive && (w.Flags & (ImGuiWindowFlags.ChildWindow | ImGuiWindowFlags.Tooltip)) == 0)
                covered = true;
        }

        if (!covered)
            return;
        for (var i = found.Count - 1; i >= 0; i--)
            Front(found[i]);
    }

    private static void Front(uint key)
    {
        if (key != 0 && ImGuiP.FindWindowByID(key) is { IsNull: false } w)
            ImGuiP.BringWindowToDisplayFront(w);
    }
}
