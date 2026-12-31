using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

// What you missed, above the chat, once you are back from being away.
public sealed class CatchUpWindow : Window
{
    private const int Most = 8;

    private readonly Plugin plugin;
    private IDisposable? style;

    public CatchUpWindow(Plugin plugin)
        : base(
            "###MurmurCatchUp",
            ImGuiWindowFlags.NoDecoration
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

    private List<CatchUp.Row> Rows => plugin.CatchUp.Rows.Where(r => !(plugin.HidesTells && Convs.IsTell(r.Last.Conv))).ToList();

    public override bool DrawConditions() =>
        plugin.CatchUp.Rows.Count > 0 && plugin.Config.Shown && ChatWindow.GameReady && plugin.Window.Width > 0 && Rows.Count > 0;

    private float tall;
    private bool over;

    // How much room it takes above the chat.
    public float Above => over ? 0 : tall;

    public override void PreDraw()
    {
        BgAlpha = 0.97f;
        var above = plugin.Window.Tucked ? plugin.Bubble.At : plugin.Window.At - new Vector2(0, plugin.Panels.Beside(DockSide.Above));
        var room = above.Y - ImGui.GetMainViewport().Pos.Y;
        // Over the chat when there is no room above it.
        over = tall > room && !plugin.Window.Tucked;
        ImGui.SetNextWindowPos(
            over ? plugin.Window.At + new Vector2(UI.Draw.Px(42), UI.Draw.Px(34)) : above - new Vector2(0, UI.Draw.Px(6)),
            ImGuiCond.Always,
            new Vector2(0, over ? 0 : 1)
        );
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii
                .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(8)))
                .Push(ImGuiStyleVar.ItemSpacing, Vector2.Zero)
                .Push(ImGuiStyleVar.WindowRounding, UI.Draw.Px(10))
        );
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public override void Update()
    {
        if (!DrawConditions())
            tall = 0;
    }

    public override void Draw()
    {
        using var _ = plugin.Cost.Of(Part.OtherWindows);
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var rows = Rows;
        var wide = Math.Clamp(plugin.Window.Width - UI.Draw.Px(16), UI.Draw.Px(250), UI.Draw.Px(420));
        var tall = UI.Draw.Px(24);
        var side = UI.Draw.Px(20);
        var from = ImGui.GetCursorScreenPos();
        UI.Draw.Text(new Vector2(from.X + UI.Draw.Px(6), UI.Draw.Top(from.Y + (side / 2))), t.Accent, "While you were away");
        ImGui.SetCursorScreenPos(from + new Vector2(wide - side, 0));
        if (UI.Draw.IconButton("dismiss", FontAwesomeIcon.Times, "Dismiss", side, UI.Draw.Px(11), t.Dim, t.Raise))
            plugin.CatchUp.Dismiss();
        ImGui.SetCursorScreenPos(from + new Vector2(0, side + UI.Draw.Px(3)));

        foreach (var row in rows.Take(Most))
        {
            using var id = ImRaii.PushId(row.Last.Number);
            var at = ImGui.GetCursorScreenPos();
            var hit = ImGui.InvisibleButton("row", new Vector2(wide, tall));
            if (ImGui.IsItemHovered())
                dl.AddRectFilled(at, at + new Vector2(wide, tall), t.Raise, UI.Draw.Px(6));
            DrawRow(row, at, wide, tall);
            if (!hit)
                continue;
            plugin.CatchUp.Remove(row);
            plugin.Window.Untuck();
            plugin.Window.GoTo(row.First);
        }

        if (rows.Count > Most)
            UI.Draw.Words($"  and {rows.Count - Most} more", t.Dim);
        tall = ImGui.GetWindowHeight() + UI.Draw.Px(6);
    }

    private void DrawRow(CatchUp.Row row, Vector2 at, float wide, float tall)
    {
        var (t, m, middle) = (plugin.Theme, row.Last, at.Y + (tall / 2));
        var x = at.X + UI.Draw.Px(6);
        var end = at.X + wide - UI.Draw.Px(6);
        var time = m.Time.ToString(plugin.Config.Clock24 ? "HH:mm" : "h:mm");
        end -= UI.Draw.Size(time, true).X;
        UI.Draw.Text(new Vector2(end, UI.Draw.Top(middle, true)), t.Dim, time, true);
        end -= UI.Draw.Px(8);

        var tell = Convs.IsTell(m.Conv);
        var colour = t.Colour(m.Conv, m.Type);
        UI.Draw.Icon(
            tell ? FontAwesomeIcon.Envelope
                : MessageStore.IsMention(m) ? FontAwesomeIcon.At
                : FontAwesomeIcon.Star,
            new Vector2(x + UI.Draw.Px(6), middle),
            colour,
            UI.Draw.Px(11)
        );
        x += UI.Draw.Px(19);
        var who = Names.Person(m.Name, m.World);
        NameArt.Text(new Vector2(x, UI.Draw.Top(middle)), t.NamePaint(m.Name, colour, null, m.Job), who, 1);
        x += UI.Draw.Size(who).X + UI.Draw.Px(6);
        var more = tell ? (row.Count > 1 ? $"+{row.Count - 1}" : "") : Names.Of(m.Conv);
        if (more.Length > 0)
        {
            UI.Draw.Text(new Vector2(x, UI.Draw.Top(middle, true)), t.Dim, more, true);
            x += UI.Draw.Size(more, true).X + UI.Draw.Px(6);
        }

        if (end - x > UI.Draw.Px(20))
            UI.Draw.Text(new Vector2(x, UI.Draw.Top(middle)), t.Ink, UI.Draw.FitMessage(StreamView.TextOf(m), end - x));
    }
}
