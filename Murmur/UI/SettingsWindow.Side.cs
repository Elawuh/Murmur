using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace Murmur.UI;

// The list on the left, and the sections of each page that it jumps to.
public sealed partial class SettingsWindow
{
    public sealed record Topic(string Name, Action<Configuration> Draw, Func<bool>? There = null);

    public sealed record Chapter(string Name, FontAwesomeIcon Icon, Topic[] Topics);

    public readonly Chapter[] Chapters;

    private Chapter[] AllChapters() =>
        [
            new(
                "Appearance",
                FontAwesomeIcon.Palette,
                [new("Theme", ThemePart), new("Colours", ColourPart), new("Window", WindowPart), new("Hiding and duties", HidePart)]
            ),
            new(
                "Chat",
                FontAwesomeIcon.Comments,
                [new("Messages", Messages), new("Tabs", Tabs), new("Tells", TellPart), new("Popouts", PopoutPart)]
            ),
            new(
                "Writing",
                FontAwesomeIcon.Keyboard,
                [
                    new("Opening and sending", Sending),
                    new("Text box", TextBox),
                    new("Suggestions", Suggesting),
                    new("Spelling", Spelling),
                    new("Sounds", Sounds),
                ]
            ),
            new(
                "Alerts",
                FontAwesomeIcon.Bell,
                [
                    new("Flashing", Flashing),
                    new("Highlighted words", Words),
                    new("Previews", Previews),
                    new("Missed messages", Missed),
                    new("Party and updates", Notices),
                ]
            ),
            new(
                "Players",
                FontAwesomeIcon.Users,
                [
                    new("Names", NamePart),
                    new("Status and targeting", Status),
                    new("Side tabs", SideTabs),
                    new("Nicknames", NicknamePart),
                    new("Favourites", FavouritePart),
                    new("Linked characters", _ => LongList("alts", Linked), () => plugin.Alts.All.Count > 0),
                ]
            ),
            new(
                "More",
                FontAwesomeIcon.EllipsisH,
                [new("Integrations", Integrations), new("Browser", Browser), new("History", HistoryPage), new("Performance", Performance)]
            ),
        ];

    private static IEnumerable<Topic> Shown(Chapter g) => g.Topics.Where(p => p.There?.Invoke() != false);

    private string group = "Appearance",
        part = "",
        jump = "";
    private bool listed = true;

    // What was clicked stays marked until the page is scrolled, also when it is too far down to get to the top.
    private (float At, int Settling) held = (-1, 0);
    private float headed;
    private readonly List<(string Name, float At)> tops = [];

    // To that section.
    public void Go(string name)
    {
        if (Array.Find(Chapters, g => g.Topics.Any(p => p.Name == name)) is not { } g)
            return;
        (group, part, jump, listed, held) = (g.Name, name, name, true, (-1, 3));
        if (plugin.Config.FoldedSettings.Remove(name))
            plugin.Save();
    }

    // To that option or heading in it, with a line around it for a moment.
    public void OpenAt(string name, string label)
    {
        OpenPages();
        Go(name);
        // An option can have the name of its section.
        pointed = (name, label == name ? "" : label, ImGui.GetTime(), false);
    }

    private void DrawGroups(Configuration c)
    {
        var room = ImGui.GetContentRegionAvail().X;
        var (gap, line) = (UI.Draw.Px(8), ImGui.GetFrameHeight());
        var full = Chapters.SelectMany(g => g.Topics).Max(p => ImGui.CalcTextSize(p.Name).X) + line + UI.Draw.Px(14);
        // The options need the room more than their names do.
        var narrow = room - full - gap < UI.Draw.Px(310);
        Side(c, narrow ? line + UI.Draw.Px(6) : full, narrow);
        ImGui.SameLine(0, gap);

        // The list may have changed it.
        var g = Array.Find(Chapters, x => x.Name == group) ?? Chapters[0];
        using var inside = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(6), UI.Draw.Px(3)));
        using var page = ImRaii.Child(
            "page" + g.Name,
            Vector2.Zero,
            false,
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.HorizontalScrollbar | ImGuiWindowFlags.AlwaysUseWindowPadding
        );
        inside.Pop();
        if (page)
            Sections(c, g);
    }

    private void Side(Configuration c, float wide, bool narrow)
    {
        using var side = ImRaii.Child("side", new Vector2(wide, 0), false, ImGuiWindowFlags.NoBackground);
        if (!side)
            return;
        // Level with the page, which has room for the line around what was looked for.
        ImGui.SetCursorPosY(UI.Draw.Px(3));
        using var close = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0, UI.Draw.Px(2)));
        foreach (var g in Chapters)
        {
            var here = g.Name == group;
            if (Row(g.Name, here, 0, g.Icon, narrow ? null : here && listed))
            {
                listed = !here || !listed;
                if (!here)
                    (group, part, jump, held) = (g.Name, g.Topics[0].Name, g.Topics[0].Name, (-1, 3));
            }

            if (narrow && ImGui.IsItemHovered())
                UI.Draw.Tip(g.Name);
            if (narrow || !here || !listed)
                continue;
            foreach (var p in Shown(g).ToList())
                if (Row(p.Name, p.Name == part, ImGui.GetFrameHeight(), null, null))
                {
                    Go(p.Name);
                    pointed = (p.Name, "", ImGui.GetTime(), true);
                }

            ImGui.Dummy(new Vector2(0, UI.Draw.Px(4)));
        }

        bool Row(string name, bool on, float from, FontAwesomeIcon? icon, bool? open)
        {
            var (at, size) = (ImGui.GetCursorScreenPos(), new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight()));
            var hit = ImGui.InvisibleButton(name, size);
            var (theme, hovered) = (plugin.Theme, ImGui.IsItemHovered());
            var back =
                icon is null && on ? Theme.Mix(theme.Raise, theme.Accent, 0.35f)
                : icon is not null ? Theme.Mix(theme.Raise, theme.Ink, hovered ? 0.12f : 0)
                : hovered ? theme.Raise
                : 0;
            if (back != 0)
                UI.Draw.List.AddRectFilled(at, at + size, back, ImGui.GetStyle().FrameRounding);
            var middle = at.Y + (size.Y / 2);
            if (icon is { } i)
                UI.Draw.Icon(i, new Vector2(at.X + (narrow ? size.X : size.Y) / 2, middle), on ? theme.Accent : theme.Dim, UI.Draw.Px(13));
            if (narrow)
                return hit;
            var x = at.X + (icon is null ? from : size.Y) + UI.Draw.Px(4);
            UI.Draw.Text(new Vector2(x, UI.Draw.Top(middle)), icon is not null || on ? theme.Ink : theme.Dim, name);
            if (open is { } o)
                Arrow(new Vector2(at.X + size.X - (size.Y / 2), middle), o);
            return hit;
        }
    }

    private void Arrow(Vector2 middle, bool open) =>
        UI.Draw.Icon(open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight, middle, plugin.Theme.Dim, UI.Draw.Px(9));

    private void Sections(Configuration c, Chapter g)
    {
        tops.Clear();
        foreach (var p in Shown(g).ToList())
        {
            drawing = p.Name;
            using var id = ImRaii.PushId(p.Name);
            if (tops.Count > 0)
                ImGui.Dummy(new Vector2(0, UI.Draw.Px(6)));
            tops.Add((p.Name, ImGui.GetCursorPosY()));
            var open = Head(c, p.Name);
            headed = ImGui.GetCursorPosY();
            if (open)
                p.Draw(c);
        }

        Follow();
    }

    private bool Head(Configuration c, string name)
    {
        var open = !c.FoldedSettings.Contains(name);
        var at = ImGui.GetCursorScreenPos();
        // As wide as what can be seen, also where the page scrolls sideways.
        var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight());
        if (ImGui.InvisibleButton("head", size))
        {
            if (open)
                c.FoldedSettings.Add(name);
            else
                c.FoldedSettings.Remove(name);
            plugin.Save();
        }

        if (jump == name)
        {
            ImGui.SetScrollHereY(0);
            jump = "";
        }

        var back = Theme.Mix(plugin.Theme.Raise, plugin.Theme.Ink, ImGui.IsItemHovered() ? 0.12f : 0);
        UI.Draw.List.AddRectFilled(at, at + size, back, ImGui.GetStyle().FrameRounding);
        PointAt("");
        var middle = at.Y + (size.Y / 2);
        Arrow(new Vector2(at.X + (size.Y / 2), middle), open);
        UI.Draw.Text(new Vector2(at.X + size.Y, UI.Draw.Top(middle)), plugin.Theme.Ink, name);
        return open;
    }

    // Marks the section that is at the top.
    private void Follow()
    {
        var now = ImGui.GetScrollY();
        if (held.Settling > 0)
        {
            held = (now, held.Settling - 1);
            return;
        }

        if (held.At >= 0 && Math.Abs(held.At - now) < 1)
            return;
        held = (-1, 0);
        foreach (var (name, at) in tops)
            if (at <= now + UI.Draw.Px(30) || name == tops[0].Name)
                part = name;
    }
}
