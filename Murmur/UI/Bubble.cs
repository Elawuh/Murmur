using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

// What is left of the chat window while it is hidden with its own button.
public sealed class Bubble : Window
{
    private readonly Plugin plugin;
    private IDisposable? style;
    private Vector2 grabbed;
    private bool dragged;

    public static Vector2 Room => new(UI.Draw.Px(42));

    public Vector2 At { get; private set; }

    public Bubble(Plugin plugin)
        : base(
            "###MurmurBubble",
            ImGuiWindowFlags.NoDecoration
                | ImGuiWindowFlags.NoBackground
                | ImGuiWindowFlags.NoMove
                | ImGuiWindowFlags.NoFocusOnAppearing
                | ImGuiWindowFlags.NoNav
                | ImGuiWindowFlags.NoSavedSettings
                | ImGuiWindowFlags.NoDocking
        )
    {
        this.plugin = plugin;
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    public override bool DrawConditions() => plugin.Config.Shown && ChatWindow.GameReady && plugin.Window.Tucked;

    // In the corner the text box was in, or where the player put it.
    public Vector2 Spot
    {
        get
        {
            var chat = plugin.Window;
            return Screens.Keep(plugin.Config.BubbleAt ?? chat.At + new Vector2(0, chat.Height - Room.Y), Room);
        }
    }

    public override void PreDraw()
    {
        At = Spot;
        ImGui.SetNextWindowPos(At, ImGuiCond.Always);
        ImGui.SetNextWindowSize(Room, ImGuiCond.Always);
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero).Push(ImGuiStyleVar.WindowMinSize, Vector2.One)
        );
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public override void Draw()
    {
        var t = plugin.Theme;
        var tells = plugin.Store.Tells.Sum(plugin.Store.Unread);
        var home = plugin.Config.CountHome ? plugin.Window.Missed : 0;
        var tip = "Show the chat" + (tells > 0 ? $"\n{tells} unread in tells" : "") + (home > 0 ? $"\n{home} new in Home" : "");
        var flash = plugin.AnyFlashes();
        var hit = Button(
            plugin,
            tells,
            flash,
            true,
            tip,
            (at, side, alpha) =>
                UI.Draw.Icon(
                    FontAwesomeIcon.CommentDots,
                    at + new Vector2(side / 2),
                    Theme.Alpha(
                        flash ? t.On
                            : tells > 0 ? t.Accent
                            : t.Ink,
                        alpha
                    ),
                    UI.Draw.Px(15)
                ),
            home
        );
        Drag();
        if (hit && !dragged)
            plugin.Window.Untuck();
        if (dragged && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            dragged = false;
            plugin.SaveQuietly();
        }

        // Popouts share these menus with the main window.
        plugin.Window.WhileTucked();
    }

    private void Drag()
    {
        if (ImGui.IsItemActivated())
            grabbed = At;
        if (!ImGui.IsItemActive() || !ImGui.IsMouseDragging(ImGuiMouseButton.Left) || plugin.Config.Locked)
            return;
        dragged = true;
        plugin.Config.BubbleAt = grabbed + ImGui.GetMouseDragDelta();
    }

    // Fills the window it is in, with room at the right for the counts.
    public static bool Button(
        Plugin plugin,
        int unread,
        bool flash,
        bool icon,
        string tip,
        Action<Vector2, float, float> face,
        int other = 0
    )
    {
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var side = UI.Draw.Px(34);
        var at = ImGui.GetWindowPos() + new Vector2(0, ImGui.GetWindowHeight() - side);
        ImGui.SetCursorScreenPos(at);
        var hit = ImGui.InvisibleButton("show", new Vector2(side));
        var hover = ImGui.IsItemHovered();
        if (hover)
            UI.Draw.Tip(tip);
        var alpha = hover || unread > 0 || other > 0 ? 1 : 0.7f;
        dl.AddRectFilled(at, at + new Vector2(side), Theme.Alpha(hover ? t.Raise : t.Bg, alpha), UI.Draw.Px(10));
        if (flash)
            dl.AddRectFilled(at, at + new Vector2(side), t.Blink(icon), UI.Draw.Px(10));
        face(at, side, alpha);
        if (unread > 0)
            Count(unread, -UI.Draw.Px(5), flash ? t.On : t.Accent, flash ? t.Accent : t.On);
        if (other > 0)
            Count(other, side - UI.Draw.Px(15), Theme.Mix(t.Raise, t.Ink, 0.12f), t.Ink);
        return hit;

        void Count(int n, float y, uint back, uint ink)
        {
            var count = n > 99 ? "99+" : n.ToString();
            var size = UI.Draw.Size(count, true);
            var tall = UI.Draw.Px(15);
            var wide = Math.Max(tall, size.X + UI.Draw.Px(7));
            var corner = at + new Vector2(side - wide + UI.Draw.Px(6), y);
            dl.AddRectFilled(corner, corner + new Vector2(wide, tall), back, tall / 2);
            UI.Draw.Centred(corner, new Vector2(wide, tall), ink, count, true);
        }
    }
}
