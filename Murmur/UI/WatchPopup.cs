using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

public sealed class WatchPopup : Window
{
    private const double Stay = 5,
        FadeIn = 0.15,
        FadeOut = 0.8;

    private readonly Plugin plugin;
    private readonly List<(string Name, string World)> who = [];
    private double left,
        shown;
    private DateTime lastDraw;
    private IDisposable? style;

    public IReadOnlyList<(string Name, string World)> Who => who;

    public WatchPopup(Plugin plugin)
        : base(
            "###MurmurLooking",
            ImGuiWindowFlags.NoDecoration
                | ImGuiWindowFlags.NoBackground
                | ImGuiWindowFlags.AlwaysAutoResize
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

    private Vector2 spot;
    private bool onLeft;

    public void Add(string name, string world)
    {
        if (!plugin.Config.WatchPopup || plugin.Config.InDutyLayout || !plugin.Window.CanFocus)
            return;
        plugin.Panels.Stir(Convs.Looking);
        if (Place() is null)
            return;
        if (who.Count == 0)
            shown = 0;
        who.Remove((name, world));
        who.Add((name, world));
        left = Stay;
    }

    // At its tab, or at the button of its popout. Nowhere while the list itself can be seen.
    private (Vector2 At, bool Left)? Place()
    {
        if (!plugin.IsPopped(Convs.Looking))
            return plugin.Side.IsOpened(SidePanel.Looking) ? null : (plugin.Side.Pointer, plugin.Side.OnLeft);
        if (plugin.Panels.ButtonWith(Convs.Looking) is not { } b)
            return null;
        var view = Screens.Of(b.At, b.Size);
        var left = b.At.X + (b.Size.X / 2) > view.Pos.X + (view.Size.X / 2);
        return (b.At + new Vector2(left ? 0 : b.Size.X, b.Size.Y / 2), left);
    }

    public override bool DrawConditions()
    {
        if (who.Count == 0)
            return false;
        if (
            left > 0
            && plugin.Config is { InDutyLayout: false, WatchPopup: true, Watchers: true, Shown: true }
            && ChatWindow.GameReady
            && !plugin.Window.Away
            && Place() is { } place
        )
        {
            (spot, onLeft) = place;
            return true;
        }

        who.Clear();
        return false;
    }

    public override void PreDraw()
    {
        ImGui.SetNextWindowPos(spot + new Vector2(UI.Draw.Px(onLeft ? -3 : 3), 0), ImGuiCond.Always, new Vector2(onLeft ? 1 : 0, 0.5f));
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
        using var _ = plugin.Cost.Of(Part.Pills);
        var now = DateTime.UtcNow;
        var since = now - lastDraw is var d && d > TimeSpan.Zero && d < TimeSpan.FromSeconds(0.5) ? d.TotalSeconds : 0;
        lastDraw = now;
        shown += since;
        left -= since;
        var t = plugin.Theme;
        var (name, world) = who[^1];
        var alpha = (float)Math.Clamp(Math.Min(shown / FadeIn, left / FadeOut), 0, 1);
        alpha = alpha * alpha * (3 - (2 * alpha));
        var label = UI.Draw.Fit(Names.Person(name, world), UI.Draw.Px(150));
        var rest = who.Count > 1 ? $" +{who.Count - 1}" : "";
        const string says = " looked your way";
        var (a, b, c) = (UI.Draw.Size(label).X, UI.Draw.Size(rest).X, UI.Draw.Size(says, true));
        var tip = UI.Draw.Px(5);
        var box = new Vector2(a + b + c.X + UI.Draw.Px(18), UI.Draw.Px(25));
        var at = ImGui.GetCursorScreenPos();
        var click = ImGui.InvisibleButton(
            "open",
            box + new Vector2(tip, 0),
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight
        );
        var hover = ImGui.IsItemHovered();
        if (hover)
        {
            left = Math.Max(left + since, FadeOut);
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            plugin.HoverFocus.Over(name, world);
            if (who.Count > 1)
                UI.Draw.Tip(string.Join("\n", who.AsEnumerable().Reverse().Take(10).Select(w => Names.Person(w.Name, w.World))));
        }

        var dl = ImGui.GetWindowDrawList();
        var back = Theme.Alpha(hover ? t.Raise : t.Bg, 0.95f * alpha);
        var from = at + new Vector2(onLeft ? 0 : tip, 0);
        dl.AddRectFilled(from, from + box, back, UI.Draw.Px(8));
        var (edge, mid) = (onLeft ? from.X + box.X : from.X, at.Y + (box.Y / 2));
        dl.AddTriangleFilled(
            new Vector2(edge, mid - tip),
            new Vector2(edge, mid + tip),
            new Vector2(edge + (onLeft ? tip : -tip), mid),
            back
        );
        var y = at.Y + ((box.Y - ImGui.GetTextLineHeight()) / 2);
        var x = from.X + UI.Draw.Px(9);
        NameArt.Text(new Vector2(x, y), t.NamePaint(name, t.Ink), label, alpha);
        UI.Draw.Text(new Vector2(x + a, y), Theme.Alpha(t.Ink, alpha), rest);
        UI.Draw.Text(new Vector2(x + a + b, at.Y + ((box.Y - c.Y) / 2)), Theme.Alpha(t.Dim, alpha), says, true);
        if (!click)
            return;
        who.Clear();
        if (!ImGui.GetIO().MouseReleased[1])
            plugin.Side.Show(SidePanel.Looking);
    }
}
