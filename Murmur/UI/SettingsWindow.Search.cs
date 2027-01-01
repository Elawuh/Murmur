using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private const double PointFor = 2.5;

    private sealed record Entry(string Group, string Page, string Section, string Label, string Help);

    private readonly List<Entry> entries = [];
    private string find = "",
        drawing = "",
        section = "";
    private bool learning;
    private string learnt = "";
    private (string Page, string Label, double At, bool Seen) pointed = ("", "", -10, true);

    private bool Searching(Configuration c)
    {
        ImGui.SetNextItemWidth(UI.Draw.Px(220));
        var was = find.Length;
        ImGui.InputTextWithHint("##find", "Search settings", ref find, 40);
        ImGui.Spacing();
        if (find.Trim().Length == 0)
            return false;
        if (was == 0 || entries.Count == 0)
            Learn(c);
        Results();
        return true;
    }

    // Every section once, out of sight, so that there is no second list of all settings to keep up to date.
    private void Learn(Configuration c)
    {
        var heights = tall.ToDictionary();
        entries.Clear();
        var at = ImGui.GetCursorPos();
        // With none at all, ImGui leaves out tables and the options in them.
        using (ImRaii.PushStyle(ImGuiStyleVar.Alpha, 0.001f))
        using (
            ImRaii.Child(
                "learn",
                Vector2.One,
                false,
                ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoBackground
            )
        )
        {
            learning = true;
            foreach (var g in Chapters)
            foreach (var p in Shown(g))
            {
                (learnt, drawing, section) = (g.Name, p.Name, "");
                using var id = ImRaii.PushId(p.Name);
                Learn(p.Name);
                p.Draw(c);
            }
            learning = false;
        }

        ImGui.SetCursorPos(at);
        tall.Clear();
        foreach (var (k, v) in heights)
            tall[k] = v;
    }

    private void Learn(string label, string help = "")
    {
        if (learning)
            entries.Add(new Entry(learnt, drawing, section, label, help));
    }

    private void Results()
    {
        var words = find.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool All(string s) => words.All(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));
        var found = entries
            .Where(e => All($"{e.Label} {e.Help} {e.Section} {e.Page} {e.Group}"))
            // That section only repeats what is on the others.
            .OrderBy(e => e.Page == "Performance")
            .DistinctBy(e => e.Label)
            .OrderBy(e => All(e.Label) ? 0 : 1)
            .Take(16)
            .ToList();
        ImGui.Spacing();
        using var scroll = Scrolling("found");
        if (!scroll)
            return;
        if (found.Count == 0)
            ImGui.TextDisabled("Nothing found");
        foreach (var e in found)
        {
            if (ImGui.Selectable($"{e.Label}##{e.Page}"))
            {
                OpenAt(e.Page, e.Label);
            }
            if (e.Help.Length > 0 && ImGui.IsItemHovered())
                UI.Draw.Tip(e.Help);
            var where = e.Page != e.Label ? $"{e.Group}, {e.Page}" : e.Group;
            ImGui.SameLine(ImGui.GetContentRegionMax().X - ImGui.CalcTextSize(where).X);
            ImGui.TextDisabled(where);
        }
    }

    // Right after the option was drawn.
    private void PointAt(string label)
    {
        if (learning || pointed.Label != label || pointed.Page != drawing)
            return;
        var left = 1 - ((ImGui.GetTime() - pointed.At) / PointFor);
        if (left <= 0)
        {
            pointed = ("", "", -10, true);
            return;
        }

        if (!pointed.Seen)
            ImGui.SetScrollHereY();
        pointed.Seen = true;
        var room = new Vector2(UI.Draw.Px(4), UI.Draw.Px(2));
        ImGui
            .GetWindowDrawList()
            .AddRect(
                ImGui.GetItemRectMin() - room,
                ImGui.GetItemRectMax() + room,
                Theme.Alpha(plugin.Theme.Accent, (float)Math.Min(1, left * 3)),
                UI.Draw.Px(4),
                ImDrawFlags.None,
                UI.Draw.Px(2)
            );
    }
}
