using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

// Friends, the free company and every linkshell, each with who is online. Only the ones that are unfolded are asked for.
public sealed partial class SideList
{
    private DateTime onlineSeen;

    private static FontAwesomeIcon GroupIcon(string id) => id == Roster.Friends ? FontAwesomeIcon.UserFriends : Names.Icon(id);

    private bool IsUnfolded(string id) => plugin.Config.OnlineOpen.Contains(id);

    private IReadOnlyList<Roster.Member> Members(string id) =>
        plugin.Roster.Of(id) is not { } all ? []
        : Word.Length == 0 ? all.Online
        : [.. all.Online.Where(m => Found(m.Name, Names.Person(m.Name, m.World), m.Where))];

    private void OnlineHead(Vector2 origin, float head)
    {
        var (t, side) = (plugin.Theme, UI.Draw.Px(20));
        ImGui.SetCursorPos(origin + new Vector2(SortAt, (head - side) / 2));
        if (UI.Draw.IconButton("refresh", FontAwesomeIcon.Sync, "Refresh", side, UI.Draw.Px(11), t.Dim, t.Raise, fade))
            plugin.Roster.Want(OpenFirst(), true);
    }

    private IEnumerable<string> OpenFirst() => plugin.Roster.Groups().OrderByDescending(IsUnfolded);

    private string OnlineNote(string id, int shown) =>
        plugin.Roster.Note(id) is { Length: > 0 } note ? note
        : shown == 0 ? "Nobody like that"
        : "";

    private float OnlineHeight()
    {
        var lines = plugin.Roster.LeftAtHome ? 1 : 0;
        foreach (var id in plugin.Roster.Groups())
        {
            lines++;
            if (!IsUnfolded(id))
                continue;
            var n = Members(id).Count;
            lines += n + (OnlineNote(id, n).Length > 0 ? 1 : 0) + (plugin.Roster.Of(id) is { Away: > 0 } ? 1 : 0);
        }

        return lines * LineHeight;
    }

    private void WhoIsOnline()
    {
        var (now, all, width) = (DateTime.UtcNow, plugin.Roster.Groups(), ImGui.GetContentRegionAvail().X);
        // Just opened.
        if (now - onlineSeen > TimeSpan.FromSeconds(2))
            plugin.Roster.Want(OpenFirst());
        onlineSeen = now;
        var i = 0;
        foreach (var id in all)
        {
            plugin.Roster.Need(id);
            GroupRow(id, width);
            if (!IsUnfolded(id))
                continue;
            var members = Members(id);
            if (OnlineNote(id, members.Count) is { Length: > 0 } note)
                Inset(note);
            foreach (var m in members)
                MemberRow(i++, m, width);
            if (plugin.Roster.Of(id) is { Away: > 0 and var away })
                Inset(Roster.AwayNote(away));
        }

        if (plugin.Roster.LeftAtHome)
            Inset(Roster.HomeNote, 6);
    }

    private void Inset(string text, float by = 21)
    {
        UI.Draw.Text(ImGui.GetCursorScreenPos() + new Vector2(UI.Draw.Px(by), UI.Draw.Px(2)), C(plugin.Theme.Dim), text);
        ImGui.Dummy(new Vector2(1, LineHeight));
    }

    private void GroupRow(string id, float width)
    {
        var (t, h, open) = (plugin.Theme, LineHeight, IsUnfolded(id));
        var from = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton("group" + id, new Vector2(width, h)))
        {
            if (open)
                plugin.Config.OnlineOpen.Remove(id);
            else
            {
                plugin.Config.OnlineOpen.Add(id);
                plugin.Roster.First(id);
            }
            plugin.SavePlaces();
        }

        var hover = ImGui.IsItemHovered();
        if (hover)
        {
            ImGui.GetWindowDrawList().AddRectFilled(from, from + new Vector2(width, h), C(t.Raise), UI.Draw.Px(5));
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        var x = width - UI.Draw.Px(6);
        UI.Draw.Icon(
            open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight,
            from + new Vector2(x - UI.Draw.Px(5), h / 2),
            C(hover ? t.Ink : t.Dim),
            UI.Draw.Px(8)
        );
        x -= UI.Draw.Px(16);
        var (number, start) = (plugin.Roster.Number(id), UI.Draw.Px(21));
        var wide = number.Length > 0 ? UI.Draw.Size(number).X + UI.Draw.Px(6) : 0;
        var name = UI.Draw.Fit(Roster.Called(id), x - start - wide);
        var colour = t.Colour(id == Roster.Friends ? Convs.Party : id);
        UI.Draw.Icon(GroupIcon(id), from + new Vector2(UI.Draw.Px(11), h / 2), C(colour), UI.Draw.Px(9));
        UI.Draw.Text(new Vector2(from.X + start, UI.Draw.Top(from.Y + (h / 2))), C(t.Ink), name);
        UI.Draw.Text(new Vector2(from.X + start + UI.Draw.Size(name).X + UI.Draw.Px(6), UI.Draw.Top(from.Y + (h / 2))), C(t.Dim), number);
    }

    private void MemberRow(int i, Roster.Member m, float width)
    {
        var (t, h, away) = (plugin.Theme, LineHeight, m.Is == Presence.Away);
        var note = string.Join("\n", new[] { away ? "Away" : "", m.Where }.Where(s => s.Length > 0));
        if (!Row(i, m.Name, m.World, width, h, note, out var from))
            return;
        var (start, faded) = (UI.Draw.Px(21), away ? 0.6f : 1);
        var name = Names.Person(m.Name, m.World);
        // The name comes first, and where they are takes what is left.
        var wide = Math.Min(UI.Draw.Size(name).X, width - start - UI.Draw.Px(6));
        var room = width - start - wide - UI.Draw.Px(16);
        ImGui
            .GetWindowDrawList()
            .AddCircleFilled(
                UI.Draw.Round(from + new Vector2(UI.Draw.Px(11), h / 2)),
                UI.Draw.Px(2.5f),
                Theme.Alpha(away ? ChatWindow.AwayDot : ChatWindow.OnlineDot, fade)
            );
        NameArt.Text(
            new Vector2(from.X + start, UI.Draw.Top(from.Y + (h / 2))),
            t.NamePaint(m.Name, t.Ink),
            UI.Draw.Fit(name, wide + 1),
            faded * fade
        );
        if (m.Where.Length == 0 || room < UI.Draw.Px(28))
            return;
        var where = UI.Draw.Fit(m.Where, room, true);
        var size = UI.Draw.Size(where, true);
        UI.Draw.Text(
            new Vector2(from.X + width - size.X - UI.Draw.Px(6), UI.Draw.Top(from.Y + (h / 2), true)),
            C(t.Dim, faded),
            where,
            true
        );
    }
}
