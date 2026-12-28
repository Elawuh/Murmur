using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class ActionsWindow
{
    private uint forJob;
    private bool pvp;
    private (string Query, uint Job, bool Pvp, bool Known) looked;
    private IReadOnlyList<Abilities.Shown> abilities = [];

    // By their icons, those of one job or whatever is searched for.
    private void PickAbility(Action<string> pick)
    {
        if (ImGui.IsWindowAppearing())
        {
            (forJob, looked) = (Abilities.Job(), default);
            Abilities.Look();
            ImGui.SetKeyboardFocusHere();
        }

        var wide = ImGui.GetContentRegionAvail().X;
        var (jobs, side) = (UI.Draw.Px(86), UI.Draw.Px(52));
        ImGui.SetNextItemWidth(wide - jobs - side - (ImGui.GetStyle().ItemSpacing.X * 2));
        ImGui.InputTextWithHint("##find", "Search", ref query, 40);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(jobs);
        using (var combo = ImRaii.Combo("##job", Abilities.Jobs.FirstOrDefault(j => j.Id == forJob).Short ?? "Job"))
            if (combo)
                foreach (var (id, shortly, name) in Abilities.Jobs)
                    if (UI.Draw.Option(shortly, name, id == forJob, ImGuiSelectableFlags.None, new Vector2(UI.Draw.Px(190), 0)))
                        (forJob, query) = (id, "");
        ImGui.SameLine();
        ImGui.Checkbox("PvP", ref pvp);

        var now = (query.Trim(), forJob, pvp, Abilities.Known);
        if (now != looked)
            (looked, abilities) = (now, Abilities.For(forJob, query.Trim(), pvp));

        using var list = ImRaii.Child("abilities", Vector2.Zero, false, ImGuiWindowFlags.NoBackground);
        if (!list)
            return;
        if (abilities.Count == 0)
        {
            ImGui.TextDisabled(
                !Abilities.Known ? "Just a moment"
                : query.Trim().Length > 0 ? "No abilities match"
                : "Pick a job or search"
            );
            return;
        }

        var tile = UI.Draw.Px(36);
        var gap = UI.Draw.Px(4);
        var across = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + gap) / (tile + gap)));
        using var space = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(gap));
        var column = 0;
        for (var i = 0; i < abilities.Count; i++)
        {
            var a = abilities[i];
            if (a.General && i > 0 && !abilities[i - 1].General)
            {
                ImGui.TextDisabled("General");
                column = 0;
            }

            if (column++ % across > 0)
                ImGui.SameLine();
            var at = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("ability" + i, new Vector2(tile)))
                pick(a.Line);
            if (!ImGui.IsItemVisible())
                continue;
            var hover = ImGui.IsItemHovered();
            UI.Draw.List.AddRectFilled(at, at + new Vector2(tile), Theme.Alpha(plugin.Theme.Raise, hover ? 1 : 0.4f), UI.Draw.Px(6));
            var edge = UI.Draw.Px(hover ? 1 : 3);
            UI.Draw.GameIcon(a.Icon, at + new Vector2(edge), new Vector2(tile - (edge * 2)));
            if (hover)
                UI.Draw.Tip(a.Jobs.Length > 0 ? $"{a.Name}\n{a.Jobs}" : a.Name);
        }
    }

    // The list stays open, as there are often several in a row.
    private void AddAbility(Core.CustomCommand c, string line)
    {
        caret = c.Put(line, caret);
        round++;
        said = "";
        plugin.SaveQuietly();
    }
}
