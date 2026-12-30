using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;

namespace Murmur.UI;

// Windows can be dragged out of the game. What belongs to one then has the monitor to stay on, not the game.
public static unsafe partial class Screens
{
    public static Func<List<(Vector2 At, Vector2 Size)>> Monitors = Read;

    // Outside the game a window is one of its own to Windows. It has to belong to the game's, or a click in the game
    // would put the game in front of it.
    public static ImGuiWindowClass Class(uint id) =>
        new()
        {
            ClassId = id,
            DockingAllowUnclassed = 1,
            ParentViewportId = uint.MaxValue,
        };

    // For the next tooltip. As soon as one sticks out of the game it becomes a window of its own to Windows, and making
    // that stops the game for a moment each time.
    public static void TipInGame()
    {
        var game = ImGui.GetMainViewport().ID;
        if (ImGui.GetWindowViewport().ID == game)
            ImGui.SetNextWindowViewport(game);
    }

    // The game, and what is outside of it.
    public static int Windows => ImGui.GetPlatformIO().Viewports.Size;

    // Whose they are, for finding out which one the game stops for. A window can have somebody's name in its title, so
    // that never goes in: one nobody is known for only has its number.
    public static string Outside(IReadOnlyCollection<string> plugins)
    {
        List<string> found = [];
        ref var all = ref ImGui.GetPlatformIO().Viewports;
        for (var i = 1; i < all.Size; i++)
        {
            var view = (ImGuiViewportP*)all[i].Handle;
            if (view->Window is null)
                continue;
            var (own, owner) = (Title(view->Window), Title(Owner(view->Window)));
            var size = view->ImGuiViewport.Size;
            found.Add($"{WhoseWindow(own, owner, view->Window->Flags, view->Window->ID, plugins)} {size.X:0}x{size.Y:0}");
        }

        return string.Join("; ", found);
    }

    // A tooltip has no parent, only the window it was made in.
    public static ImGuiWindow* Owner(ImGuiWindow* window)
    {
        if (window->Flags.HasFlag(ImGuiWindowFlags.Tooltip) && window->ParentWindowInBeginStack is not null)
            window = window->ParentWindowInBeginStack;
        // From a pane to its window, from a menu to what it was opened in, and so on.
        for (var i = 0; i < 8; i++)
        {
            var up = window->RootWindow is not null ? window->RootWindow : window;
            up = up->RootWindowPopupTree is not null ? up->RootWindowPopupTree : up;
            if (up == window)
                break;
            window = up;
        }

        return window;
    }

    private static string Title(ImGuiWindow* window) => Marshal.PtrToStringUTF8((nint)window->Name) ?? "";

    public static string WhoseWindow(string own, string owner, ImGuiWindowFlags flags, uint id, IReadOnlyCollection<string> plugins)
    {
        var kind =
            flags.HasFlag(ImGuiWindowFlags.Tooltip) ? "tooltip"
            : flags.HasFlag(ImGuiWindowFlags.ChildMenu) ? "menu"
            : flags.HasFlag(ImGuiWindowFlags.Popup) ? "popup"
            : "window";
        foreach (var title in new[] { own, owner })
        {
            if (Ours().Match(title) is { Success: true } ours)
                return $"{(ours.Groups[1].Value is { Length: > 0 } part ? "Murmur " + part : "Murmur")} {kind}";
            if (plugins.Where(p => p.Length > 3 && title.Contains(p, StringComparison.OrdinalIgnoreCase)).MaxBy(p => p.Length) is { } known)
                return $"{known} {kind}";
        }

        return $"unknown {kind} {id:X8}";
    }

    [GeneratedRegex("###Murmur([A-Za-z]*)")]
    private static partial Regex Ours();

    public static (Vector2 Pos, Vector2 Size) Game => (ImGui.GetMainViewport().Pos, ImGui.GetMainViewport().Size);

    public static (Vector2 Pos, Vector2 Size) Of(Vector2 at, Vector2 size)
    {
        var game = Game;
        if (Holds(game, at) && Holds(game, at + size))
            return game;
        foreach (var m in Monitors())
            if (Holds(m, at + (size / 2)))
                return m;
        return game;
    }

    public static Vector2 Keep(Vector2 at, Vector2 size)
    {
        var on = Of(at, size);
        return Vector2.Clamp(at, on.Pos, Vector2.Max(on.Pos, on.Pos + on.Size - size));
    }

    // For the end of a menu. ImGui only places it when it opens, and some get longer after that.
    public static void KeepMenu()
    {
        var at = ImGui.GetWindowPos();
        if (Keep(at, ImGui.GetWindowSize()) is var to && to != at)
            ImGui.SetWindowPos(to);
    }

    private static bool Holds((Vector2 Pos, Vector2 Size) area, Vector2 p) =>
        p.X >= area.Pos.X && p.Y >= area.Pos.Y && p.X <= area.Pos.X + area.Size.X && p.Y <= area.Pos.Y + area.Size.Y;

    private static List<(Vector2 At, Vector2 Size)> Read()
    {
        var all = new List<(Vector2, Vector2)>();
        if (!ImGui.GetIO().ConfigFlags.HasFlag(ImGuiConfigFlags.ViewportsEnable))
            return all;
        ref var monitors = ref ImGui.GetPlatformIO().Monitors;
        for (var i = 0; i < monitors.Size; i++)
            all.Add((monitors[i].WorkPos, monitors[i].WorkSize));
        return all;
    }
}
