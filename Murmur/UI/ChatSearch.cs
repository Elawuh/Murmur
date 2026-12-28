using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

// Searching, and showing only one player: in every chat for the main window, in its own for a popout.
public sealed class ChatSearch(Plugin plugin, string? conv = null)
{
    private const int Most = 500;

    private string query = "",
        searched = "";
    private bool focus;
    private List<ChatMessage> found = [];
    private int foundVersion;
    private int theirsAt = -1;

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
        found = [];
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
            var name = "Only " + Names.Mask.Name(p.Name) + (plugin.Alts.Of(p.Name, p.World) is null ? "" : " and alts");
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
            stream.Draw(area, $"only:{p.Name}@{p.World}", Theirs, theirsAt, conv is null || Convs.IsTab(conv), "Nothing from them yet");
            return true;
        }

        var q = query.Trim();
        if (!Finding || q.Length == 0)
            return false;
        if (q != searched)
        {
            searched = q;
            found = conv is null ? plugin.Store.Search(q, Most, battle) : MessageStore.Search(plugin.Store.Get(conv), q, Most);
            foundVersion++;
        }

        stream.Draw(area, "find:" + searched, found, foundVersion, conv is null || Convs.IsTab(conv), "No messages match");
        return true;
    }

    private List<ChatMessage> From(IReadOnlyList<(string Name, string World)> who) =>
        conv is null
            ? plugin.Store.From(who, 1000)
            : plugin.Store.Get(conv).Where(m => who.Any(w => m.Name == w.Name && (w.World.Length == 0 || m.World == w.World))).ToList();
}
