using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

// Searching, and showing only one player: in every chat for the main window, in its own for a popout.
public sealed class ChatSearch(Plugin plugin, string? conv = null)
{
    // Typing goes on for a moment before the saved chat is read.
    private const double Pause = 0.25;

    private readonly LogReader saved = new(plugin.History);

    private string query = "",
        searched = "";
    private bool focus;
    private List<ChatMessage> loaded = [],
        found = [];
    private List<ChatMessage>? learned;
    private int foundVersion,
        grown;
    private double readAt = -1;
    private bool more;
    private int theirsAt = -1;

    // Who has a nickname like what is searched for.
    private IReadOnlySet<(string Name, string World)>? named;

    public bool Finding { get; private set; }

    public (string Name, string World)? Only { get; private set; }

    public List<ChatMessage> Theirs { get; private set; } = [];

    public bool On => Finding || Only is not null;

    public IReadOnlyList<(string Name, string World)> People =>
        conv is null
            ? plugin.Store.People
            : plugin
                .Store.Get(conv)
                .Where(m => m is { Mine: false, Name.Length: > 0 })
                .Reverse()
                .Select(m => (m.Name, m.World))
                .Distinct()
                .ToList();

    public void Start(string text = "") => (Finding, focus, query) = (true, true, text);

    public void ShowOnly(string name, string world)
    {
        Close();
        Only = (name, world);
        theirsAt = -1;
    }

    public void Close()
    {
        Finding = false;
        query = searched = "";
        Only = null;
        Theirs = [];
        loaded = found = [];
        saved.Stop();
        readAt = -1;
    }

    public Tool Button =>
        new(
            "find",
            On ? Dalamud.Interface.FontAwesomeIcon.Times : Dalamud.Interface.FontAwesomeIcon.Search,
            Only is not null ? "Show everyone again"
                : Finding ? "Close search"
                : "Search messages",
            () =>
            {
                if (On)
                    Close();
                else
                    Start();
            }
        )
        {
            Lit = On,
        };

    public Tool More => new("more", Dalamud.Interface.FontAwesomeIcon.SlidersH, "Search the chat logs", () =>
        {
            var find = query.Trim();
            Close();
            plugin.Logs.OpenLogs(conv ?? "", find);
        });

    // In place of the title.
    public void DrawTitle(float width, string hint, float fade)
    {
        var t = plugin.Theme;
        if (Finding)
        {
            if (focus)
                ImGui.SetKeyboardFocusHere();
            focus = false;
            ImGui.SetNextItemWidth(width);
            using var c = ImRaii.PushColor(ImGuiCol.FrameBg, 0u).Push(ImGuiCol.FrameBgHovered, 0u).Push(ImGuiCol.FrameBgActive, 0u);
            using var s = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero);
            ImGui.InputTextWithHint("##find", hint, ref query, 80);
        }
        else if (Only is { } p)
        {
            var name = "Only " + Names.Person(p.Name, p.World) + (plugin.Alts.Of(p.Name, p.World) is null ? "" : " and alts");
            UI.Draw.Text(
                ImGui.GetCursorScreenPos(),
                Theme.Alpha(plugin.Config.NameColours ? t.NameColour(p.Name) : t.Accent, fade),
                UI.Draw.Fit(name, width)
            );
        }
    }

    // False when there is nothing to look for, so everything is shown.
    public bool DrawFound(StreamView stream, Vector2 area, bool battle = false)
    {
        if (Only is { } p)
        {
            if (theirsAt != plugin.Store.Total)
                (Theirs, theirsAt) = (From(plugin.Alts.Everyone(p.Name, p.World)), plugin.Store.Total);
            stream.Above = "";
            stream.Draw(area, $"only:{p.Name}@{p.World}", Theirs, theirsAt, conv is null || Convs.IsTab(conv), "Nothing from them yet");
            return true;
        }

        var q = query.Trim();
        if (!Finding || q.Length == 0)
        {
            stream.Above = "";
            return false;
        }

        if (q != searched)
        {
            searched = q;
            named = Names.Mask.On ? null : plugin.Nicknames.Like(q);
            loaded = found = conv is null
                ? plugin.Store.Search(q, LogReader.Most, battle, named)
                : MessageStore.Search(plugin.Store.Get(conv), q, LogReader.Most, named);
            foundVersion++;
            more = false;
            saved.Stop();
            // The battle log isn't saved.
            readAt = !battle && plugin.Config.SaveHistory && plugin.Character.Length > 0 ? ImGui.GetTime() + Pause : -1;
        }

        Saved(battle);
        if (Names.Mask.On && !ReferenceEquals(learned, found))
        {
            learned = found;
            foreach (var name in found.Where(m => m.HasSender).Select(m => m.Name).Distinct())
                Names.Mask.Learn(name, true);
        }

        var busy = saved.Busy || readAt >= 0;
        stream.Grown = grown;
        stream.Above =
            busy ? "Looking further back..."
            : more ? $"These are the newest {LogReader.Most:N0}. Add a word to find older ones"
            : "";
        stream.Draw(
            area,
            "find:" + searched,
            found,
            foundVersion,
            conv is null || Convs.IsTab(conv),
            busy ? "Looking through your saved chat..." : "No messages match"
        );
        return true;
    }

    private void Saved(bool battle)
    {
        if (battle)
            return;
        if (readAt >= 0 && ImGui.GetTime() >= readAt)
        {
            readAt = -1;
            var (within, wanted) = conv is null ? (null, null) : plugin.Older.Of(conv);
            saved.Start(
                new LogReader.Query(plugin.Character, default, searched, new HashSet<string>(), null)
                {
                    Within = within,
                    Wanted = wanted,
                    Everyone = false,
                    Named = named,
                }
            );
        }

        if (saved.Take() is not { } r)
            return;
        foreach (var m in r.Messages)
            m.Conv = plugin.Renames.Conv(m.Conv);
        (found, more) = (LogReader.Together(r.Messages, loaded), r.More);
        foundVersion++;
        grown++;
    }

    private List<ChatMessage> From(IReadOnlyList<(string Name, string World)> who) =>
        conv is null
            ? plugin.Store.From(who, 1000)
            : plugin.Store.Get(conv).Where(m => who.Any(w => m.Name == w.Name && (w.World.Length == 0 || m.World == w.World))).ToList();
}
