using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class ActionsWindow
{
    private static float PillWidth(string label, bool small = false) => UI.Draw.Size(label, small).X + UI.Draw.Px(small ? 32 : 40);

    private bool Pill(
        string label,
        FontAwesomeIcon icon,
        bool main = false,
        bool off = false,
        bool lit = false,
        float wide = 0,
        bool small = false
    )
    {
        var (t, at, own) = (plugin.Theme, ImGui.GetCursorScreenPos(), PillWidth(label, small));
        var size = new Vector2(Math.Max(wide, own), UI.Draw.Px(small ? 25 : 28));
        var hit = ImGui.InvisibleButton("pill" + label, size) && !off;
        var hover = ImGui.IsItemHovered() && !off;
        var there = off ? 0.4f : 1;
        var back =
            main ? Theme.Alpha(t.Accent, (hover ? 0.88f : 1) * there)
            : lit ? t.Line
            : Theme.Alpha(t.Raise, (hover ? 1 : 0.6f) * there);
        UI.Draw.List.AddRectFilled(at, at + size, back, size.Y / 2);
        var ink = Theme.Alpha(main ? t.On : t.Ink, there);
        // In the middle, where there is more room than it needs.
        var (x, middle) = (at.X + ((size.X - own) / 2), at.Y + (size.Y / 2));
        var mark = Theme.Alpha(
            main ? t.On
                : lit ? t.Accent
                : t.Dim,
            there
        );
        UI.Draw.Icon(icon, new Vector2(x + UI.Draw.Px(small ? 14 : 17), middle), mark, UI.Draw.Px(small ? 10 : 11));
        var from = new Vector2(x + UI.Draw.Px(small ? 23 : 28), UI.Draw.Top(middle, small));
        UI.Draw.Text(UI.Draw.Round(from), ink, label, small);
        return hit;
    }

    // A line of the list: its face on a tile, its name and what it does.
    private bool Entry(string id, string name, string does, bool on, float indent, Action<Vector2, float> face, string line, float end = 0)
    {
        var t = plugin.Theme;
        var at = ImGui.GetCursorScreenPos() + new Vector2(indent, 0);
        ImGui.SetCursorScreenPos(at);
        var size = new Vector2(Math.Max(UI.Draw.Px(40), ImGui.GetContentRegionAvail().X), UI.Draw.Px(40));
        var hit = ImGui.InvisibleButton("entry" + id, size);
        if (!ImGui.IsItemVisible())
            return hit;
        if (on || ImGui.IsItemHovered())
            UI.Draw.List.AddRectFilled(at, at + size, Theme.Alpha(t.Raise, on ? 1 : 0.5f), UI.Draw.Px(10));
        var side = UI.Draw.Px(28);
        Tile(at + new Vector2(UI.Draw.Px(6)), side, on ? t.Side : Theme.Alpha(t.Raise, 0.7f), face);
        var x = at.X + side + UI.Draw.Px(15);
        var room = at.X + size.X - x - UI.Draw.Px(plugin.Commands.Missing(line) ? 26 : 6) - end;
        Warn(line, at + new Vector2(size.X - UI.Draw.Px(15) - end, size.Y / 2));
        UI.Draw.Text(new Vector2(x, at.Y + UI.Draw.Px(4)), t.Ink, UI.Draw.Fit(name, room));
        UI.Draw.Text(new Vector2(x, at.Y + UI.Draw.Px(21)), t.Dim, UI.Draw.Fit(does, room, true), true);
        return hit;
    }

    // A sign for a command that isn't there.
    private void Warn(string line, Vector2 middle, string? from = null)
    {
        if (!plugin.Commands.Missing(line))
            return;
        UI.Draw.Icon(
            FontAwesomeIcon.ExclamationTriangle,
            middle,
            plugin.Theme.Colour(Convs.Alerts, XivChatType.ErrorMessage),
            UI.Draw.Px(12)
        );
        var reach = new Vector2(UI.Draw.Px(10));
        if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(middle - reach, middle + reach))
            UI.Draw.Tip(CustomCommands.Gone(line, from));
    }

    private static void Tile(Vector2 at, float side, uint back, Action<Vector2, float> face)
    {
        UI.Draw.List.AddRectFilled(at, at + new Vector2(side), back, side * 0.3f);
        face(at + new Vector2(side / 2), side * 0.62f);
    }

    // What is being changed: a big tile, its name to type in, and a word about it.
    private void Head(Action<Vector2, float> face, Action? tile, Action name, bool slash, string about, bool wrong)
    {
        var (t, side, top) = (plugin.Theme, UI.Draw.Px(48), ImGui.GetCursorPos());
        var at = ImGui.GetCursorScreenPos();
        if (tile is null)
            ImGui.Dummy(new Vector2(side));
        else if (ImGui.InvisibleButton("tile", new Vector2(side)))
            ImGui.OpenPopup("tile");
        Tile(at, side, tile is not null && ImGui.IsItemHovered() ? t.Line : t.Raise, face);
        if (tile is not null)
        {
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("Change its look");
            using var pad = Roomy();
            using var popup = ImRaii.Popup("tile");
            if (popup)
                tile();
        }

        var x = top.X + side + UI.Draw.Px(12);
        if (slash)
        {
            ImGui.SetCursorPos(new Vector2(x, top.Y + ImGui.GetStyle().FramePadding.Y));
            UI.Draw.Words("/", t.Dim);
            x += UI.Draw.Px(9);
        }

        ImGui.SetCursorPos(new Vector2(x, top.Y));
        ImGui.SetNextItemWidth(Math.Min(UI.Draw.Px(260), ImGui.GetContentRegionAvail().X - UI.Draw.Px(82)));
        if (nameIt)
            ImGui.SetKeyboardFocusHere();
        nameIt = false;
        name();
        x = top.X + side + UI.Draw.Px(12);
        UI.Draw.Text(
            ImGui.GetWindowPos() + new Vector2(x, top.Y + UI.Draw.Px(29)),
            wrong ? t.Accent : t.Dim,
            UI.Draw.Fit(about, ImGui.GetWindowWidth() - x)
        );
        ImGui.SetCursorPos(new Vector2(top.X, top.Y + side));
        ImGui.Dummy(new Vector2(1, UI.Draw.Px(4)));
    }

    private void Face(CustomCommand c, Vector2 middle, float size)
    {
        if (c.Macro || c.Lines().Count != 1)
            UI.Draw.Icon(c.Macro ? FontAwesomeIcon.Scroll : FontAwesomeIcon.ListUl, middle, plugin.Theme.Accent, size * 0.72f);
        else
            Face(c.Lines()[0], middle, size);
    }

    // What a line does, at a glance.
    private void Face(string line, Vector2 middle, float size)
    {
        var t = plugin.Theme;
        line = line.Trim();
        if (CommandParser.Parse(line + " ") is { Kind: not CommandParser.Kind.None } told)
            UI.Draw.Icon(FontAwesomeIcon.Comment, middle, told.Target is { } to ? t.Colour(to) : t.Ink, size * 0.75f);
        else if (line.StartsWith("/wait", StringComparison.OrdinalIgnoreCase))
            UI.Draw.Icon(FontAwesomeIcon.HourglassHalf, middle, t.Dim, size * 0.75f);
        else if (line.Length == 0)
            UI.Draw.Icon(FontAwesomeIcon.Pen, middle, Theme.Alpha(t.Dim, 0.5f), size * 0.65f);
        else if (line[0] != '/')
            UI.Draw.Icon(FontAwesomeIcon.Comment, middle, t.Colour(plugin.Window.Input.Target), size * 0.75f);
        else
        {
            plugin.Buttons.Face(new BarButton { Line = line }, middle, size);
            var half = new Vector2(size / 2);
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(middle - half, middle + half) && Abilities.About(line) is { } ability)
                UI.Draw.Tip(ability.Jobs.Length > 0 ? $"{ability.Name}\n{ability.Jobs}" : ability.Name);
        }
    }
}
