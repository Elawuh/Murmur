using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Murmur.Game;

namespace Murmur.UI;

// A plugin's command closes its window when that is open, also when it is folded or lost behind others. Then it is
// opened again, in front. Which window belongs to a command shows in what opens and closes right after it.
public sealed unsafe class CommandWindows(Plugin plugin)
{
    // In frames. The chat box can take the front back in the first few.
    private const int Wait = 15,
        Hold = 5;

    // Of a window: how many points across and down are looked at, and which part of them has to be in sight.
    private const int Points = 8;
    private const float InSight = 0.6f;

    private const ImGuiWindowFlags NotReal =
        ImGuiWindowFlags.Tooltip | ImGuiWindowFlags.Popup | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMouseInputs;

    private readonly Dictionary<string, uint> learned = [];

    // What was open before the command, and whether it could be seen.
    private Dictionary<uint, bool> before = [];
    private string command = "";
    private bool again;
    private int waiting,
        holding;
    private uint front;

    public Func<string, bool> Run = line => Svc.Commands.ProcessCommand(line);

    // Before it reaches the plugin. One with something after it is seldom about the window.
    public void Sent(string line)
    {
        command = "";
        if (!plugin.Config.RaiseWindows || !Svc.Commands.Commands.ContainsKey(line))
            return;
        var g = ImGui.GetCurrentContext();
        before = Open(g).ToDictionary(w => w.ID, w => Seen(g, w));
        (command, again, waiting) = (line, false, Wait);
    }

    // After everything is drawn.
    public void Update()
    {
        if (command.Length == 0 && holding == 0)
            return;
        var g = ImGui.GetCurrentContext();
        var open = Open(g);
        if (command.Length > 0)
            Watch(g, open);
        if (holding == 0)
            return;
        var w = open.Find(w => w.ID == front);
        if (w.IsNull)
        {
            holding = 0;
            return;
        }

        Raise(w, holding-- == Hold);
    }

    private void Watch(ImGuiContextPtr g, List<ImGuiWindowPtr> open)
    {
        if (open.Find(w => !before.ContainsKey(w.ID)) is { IsNull: false } opened)
        {
            learned[command] = opened.ID;
            Bring(opened.ID);
        }
        else if (before.Keys.FirstOrDefault(id => !open.Exists(w => w.ID == id)) is > 0 and var closed)
        {
            learned[command] = closed;
            if (again || before[closed])
            {
                command = "";
                return;
            }

            before.Remove(closed);
            (again, waiting) = (true, Wait);
            Run(command);
        }
        else if (--waiting <= 0)
        {
            // Some only ever open theirs, so it can have been open already.
            if (!again && Known(open) is > 0 and var id && !before[id])
                Bring(id);
            command = "";
        }
    }

    private uint Known(List<ImGuiWindowPtr> open)
    {
        if (learned.TryGetValue(command, out var id))
            return open.Exists(w => w.ID == id) ? id : 0;
        if (!Svc.Commands.Commands.TryGetValue(command, out var info) || PluginIcons.Of(info)?.Name is not { Length: > 3 } name)
            return 0;
        var named = open.FindAll(w => Title(w).Contains(name, StringComparison.OrdinalIgnoreCase));
        return named.Count == 1 ? named[0].ID : 0;
    }

    private void Bring(uint id) => (command, front, holding) = ("", id, Hold);

    // The keyboard stays with what has it, which can be the chat box.
    private static void Raise(ImGuiWindowPtr w, bool first)
    {
        ImGuiP.SetWindowCollapsed(w, false);
        if (w.DockIsActive && !w.DockNode.IsNull && !w.DockNode.TabBar.IsNull)
            w.DockNode.TabBar.NextSelectedTabId = w.TabId;
        ImGuiP.BringWindowToDisplayFront(Whole(w));
        // Outside the game it is a window of its own to Windows as well.
        if (first && w.ViewportId != ImGui.GetMainViewport().ID && ImGui.FindViewportByID(w.ViewportId) is { IsNull: false } own)
            SetWindowPos((nint)own.PlatformHandleRaw, 0, 0, 0, 0, 0, KeepSize | KeepPlace | KeepKeyboard);
    }

    private static List<ImGuiWindowPtr> Open(ImGuiContextPtr g)
    {
        var all = new List<ImGuiWindowPtr>();
        for (var i = 0; i < g.Windows.Size; i++)
        {
            var w = g.Windows[i];
            // One that is docked counts as a part of what it is docked in.
            if (
                (w.Active || w.WasActive)
                && (w.Flags & NotReal) == 0
                && (w.DockIsActive || (w.Flags & (ImGuiWindowFlags.ChildWindow | ImGuiWindowFlags.NoTitleBar)) == 0)
                && w.DockNodeAsHost.IsNull
                && !w.IsFallbackWindow
            )
                all.Add(w);
        }

        return all;
    }

    private static bool Seen(ImGuiContextPtr g, ImGuiWindowPtr w)
    {
        var whole = Whole(w);
        if (whole.Collapsed || w.Collapsed || (w.DockIsActive && !w.DockTabIsVisible))
            return false;
        var above = new List<(Vector2 From, Vector2 To)>();
        for (var i = g.Windows.Size - 1; i >= 0 && g.Windows[i].ID != whole.ID; i--)
            if (
                g.Windows[i] is var o
                && o.WasActive
                && !o.Hidden
                && (o.Flags & (NotReal | ImGuiWindowFlags.ChildWindow)) == 0
                && Whole(o).ID != whole.ID
            )
                above.Add((o.Pos, o.Pos + o.Size));
        var seen = 0;
        for (var x = 0; x < Points; x++)
        for (var y = 0; y < Points; y++)
        {
            var p = w.Pos + (w.Size * new Vector2(x + 0.5f, y + 0.5f) / Points);
            if (!above.Exists(a => p.X >= a.From.X && p.Y >= a.From.Y && p.X < a.To.X && p.Y < a.To.Y))
                seen++;
        }

        return seen >= Points * Points * InSight;
    }

    private static ImGuiWindowPtr Whole(ImGuiWindowPtr w) => w.RootWindowDockTree.IsNull ? w : w.RootWindowDockTree;

    private static string Title(ImGuiWindowPtr w) => Marshal.PtrToStringUTF8((nint)w.Name) ?? "";

    private const uint KeepSize = 1,
        KeepPlace = 2,
        KeepKeyboard = 16;

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint how);
}
