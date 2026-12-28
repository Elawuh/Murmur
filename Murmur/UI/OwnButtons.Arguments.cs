using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;
using Murmur.Text;

namespace Murmur.UI;

// What a button has behind its arrow: others, and what can go after its command.
public sealed partial class OwnButtons
{
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(10);
    private readonly Dictionary<string, (IReadOnlyList<Suggestion> After, DateTime At)> after = [];

    public IReadOnlyList<Suggestion> Known(BarButton b) => b.Tool.Length == 0 && b.Line.StartsWith('/') ? After(b.Line.Trim() + " ") : [];

    public bool TakesArguments(BarButton b) =>
        b.Tool.Length == 0 && b.Line.StartsWith('/') && (b.Words.Count > 0 || Known(b).Any(s => BarButtons.Shows(b, s.Insert)));

    public bool HasMore(BarButton b) => !BarButtons.OnlyOpens(b) && ((b.Folder && b.Items.Count > 0) || (b.Arguments && TakesArguments(b)));

    public void Inside(BarButton b, IReadOnlyList<Tool> tools, ChatInput input)
    {
        var also = b.Arguments && TakesArguments(b);
        if (b.Items.Count > 0 || !also)
            List(b, tools, input);
        if (also && b.Items.Count > 0)
            ImGui.Separator();
        if (!also)
            return;
        var line = b.Line.Trim() + " ";
        Arguments(line, input, s => BarButtons.Shows(b, s.Insert));
        foreach (var word in b.Words)
            if (ImGui.MenuItem(word))
                Press(line + word, input);
    }

    // Those right behind the line, not ones that finish a word in it.
    private IReadOnlyList<Suggestion> After(string line)
    {
        var now = DateTime.UtcNow;
        if (after.TryGetValue(line, out var had) && now - had.At < Fresh)
            return had.After;
        if (after.Count > 200)
            after.Clear();
        var found = PluginHelp.Of(line.Split(' ')[0])?.Find(line);
        IReadOnlyList<Suggestion> all = found is { } f && f.Start == line.Length ? f.Items : [];
        after[line] = (all, now);
        return all;
    }

    private void Arguments(string line, ChatInput input, Func<Suggestion, bool>? wanted = null)
    {
        foreach (var (s, i) in After(line).Select((s, i) => (s, i)).ToList())
        {
            if (wanted?.Invoke(s) == false)
                continue;
            using var id = ImRaii.PushId(i);
            var whole = line + s.Insert;
            if (After(whole).Count > 0)
            {
                Limit();
                using var menu = ImRaii.Menu(s.Label);
                if (menu)
                    Arguments(whole, input);
            }
            else if (ImGui.MenuItem(s.Label, UI.Draw.Fit(s.Detail, UI.Draw.Px(220))))
            {
                // The rest is for the player to type.
                if (whole[^1] is not (' ' or '"'))
                    Press(whole, input);
                else if (input.HasText)
                    input.Fail("Send or clear what you're writing first.");
                else
                    input.StartCommand(whole);
            }
        }
    }

    // A long menu scrolls.
    public static void Limit() =>
        ImGui.SetNextWindowSizeConstraints(
            Vector2.Zero,
            new Vector2(3000, Math.Min(UI.Draw.Px(340), ImGui.GetMainViewport().Size.Y * 0.6f))
        );

    // Pointing at it opens the rest, a click does what it is for.
    private void WithMore(BarButton b, IReadOnlyList<Tool> tools, ChatInput input)
    {
        var at = ImGui.GetCursorScreenPos();
        var end = at + new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeight());
        var here = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByPopup) && ImGui.IsMouseHoveringRect(at, end);
        Limit();
        using (var menu = ImRaii.Menu(Pad + Title(b)))
            if (menu)
                Inside(b, tools, input);
        Mark(b, at);
        if (!here)
            return;
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Right))
            plugin.ActionEditor.Open(b);
        else if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
            Press(b, input);
        else
            return;
        ImGui.CloseCurrentPopup();
    }
}
