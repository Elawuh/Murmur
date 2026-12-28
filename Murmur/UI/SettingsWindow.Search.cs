using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private const double PointFor = 2.5;

    private sealed record Entry(string Page, string Section, string Label, string Help);

    private readonly List<Entry> entries = [];
    private string find = "",
        drawing = "",
        section = "",
        open = "";
    private bool learning;
    private (string Page, string Label, double At, bool Seen) pointed = ("", "", -10, true);

    private (string Name, Action<Configuration> Draw)[] Pages =>
        [
            ("Look", Look),
            ("Colours", ColourPage),
            ("Messages", Messages),
            ("Typing", Typing),
            ("Alerts", Alerts),
            ("Tabs", Tabs),
            ("Players", Players),
            ("Integrations", Integrations),
            ("Browser", Browser),
            ("Performance", Performance),
            ("History", HistoryPage),
        ];

    private bool Searching(Configuration c)
    {
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        var was = find.Length;
        ImGui.InputTextWithHint("##find", "Search settings", ref find, 40);
        ImGui.SameLine();
        if (ImGui.Button("Actions and macros"))
            plugin.ActionEditor.Open();
        ImGui.SameLine();
        if (Choice("Help", helping))
            (helping, find) = (!helping, "");
        if (find.Trim().Length == 0)
            return false;
        helping = false;
        if (was == 0 || entries.Count == 0)
            Learn(c);
        Results();
        return true;
    }

    // Every page once, out of sight, so that there is no second list of all settings to keep up to date.
    private void Learn(Configuration c)
    {
        var heights = tall.ToDictionary();
        entries.Clear();
        var at = ImGui.GetCursorPos();
        using (ImRaii.PushStyle(ImGuiStyleVar.Alpha, 0f))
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
            foreach (var (name, draw) in Pages)
            {
                (drawing, section) = (name, "");
                using var id = ImRaii.PushId(name);
                draw(c);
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
            entries.Add(new Entry(drawing, section, label, help));
    }

    private void Results()
    {
        var words = find.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool All(string s) => words.All(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));
        var found = entries
            .Where(e => All($"{e.Label} {e.Help} {e.Section} {e.Page}"))
            // The Performance page only repeats what is on the others.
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
                (open, find) = (e.Page, "");
                pointed = (e.Page, e.Label, ImGui.GetTime(), false);
            }
            if (e.Help.Length > 0 && ImGui.IsItemHovered())
                UI.Draw.Tip(e.Help);
            var where = e.Section.Length > 0 && e.Section != e.Label ? $"{e.Page}, {e.Section}" : e.Page;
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
