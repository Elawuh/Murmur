using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;
using Murmur.Text;

namespace Murmur.UI;

public sealed partial class ActionsWindow
{
    private static readonly (string Sign, string Name)[] Someone =
    [
        ("<t>", "Target"),
        ("<me>", "Me"),
        ("<tt>", "Target's target"),
        ("<f>", "Focus target"),
        ("<mo>", "Under the mouse"),
        ("<r>", "Last tell"),
        ("<1>", "First in the party"),
    ];

    private float used;
    private string query = "";
    private List<CommandEntry> found = [];

    private void AddRow(CustomCommand c)
    {
        used = 0;
        Drop("Message", FontAwesomeIcon.Comment, 0, () =>
        {
            foreach (var t in plugin.Window.Input.Available())
                using (ImRaii.PushColor(ImGuiCol.Text, plugin.Theme.Colour(t)))
                    if (UI.Draw.Option(Names.Of(t), t.Prefix, false, ImGuiSelectableFlags.None, new Vector2(UI.Draw.Px(220), 0)))
                        AddLine(c, t.Prefix);
        });
        Drop("Emote", FontAwesomeIcon.Smile, 300, () => Search(true, s => AddLine(c, s)));
        Drop("Command", FontAwesomeIcon.Terminal, 300, () => Search(false, s => AddLine(c, s)));
        Drop("Ability", FontAwesomeIcon.Fire, 340, () => PickAbility(s => AddAbility(c, s)));
        Drop("Wait", FontAwesomeIcon.HourglassHalf, 0, () =>
        {
            foreach (var n in new[] { 1, 2, 3, 5, 10, 30 })
                if (
                    ImGui.Selectable(
                        n == 1 ? "1 second" : $"{n} seconds",
                        false,
                        ImGuiSelectableFlags.None,
                        new Vector2(UI.Draw.Px(150), 0)
                    )
                )
                    AddLine(c, $"/wait {n}");
            ImGui.TextDisabled($"Or type up to {CustomCommand.LongestWait}.");
        });
        Drop("Target", FontAwesomeIcon.Crosshairs, 0, () =>
        {
            if (
                !c.Macro
                && ImGui.Selectable("What you type after its name", false, ImGuiSelectableFlags.None, new Vector2(UI.Draw.Px(190), 0))
            )
                AddHere(c, CustomCommand.Typed);
            foreach (var (sign, name) in Someone)
                if (ImGui.Selectable($"{name}  {sign}", false, ImGuiSelectableFlags.None, new Vector2(UI.Draw.Px(190), 0)))
                    AddHere(c, sign);
        });
        Drop("Symbols", FontAwesomeIcon.Heart, 330, () =>
            Symbols.Draw(plugin, "", s =>
            {
                c.Text = c.Text.Insert(caret = Math.Clamp(caret, 0, c.Text.Length), s);
                caret += s.Length;
                round++;
                plugin.SaveQuietly();
            })
        );
    }

    // On along the line while there is room.
    private void Flow(float wide)
    {
        var gap = UI.Draw.Px(5);
        if (used > 0 && used + wide <= ImGui.GetWindowWidth())
            ImGui.SameLine(0, gap);
        else
            used = ImGui.GetCursorPosX();
        used += wide + gap;
    }

    // Opens a list below it.
    private void Drop(string name, FontAwesomeIcon icon, float width, Action draw)
    {
        Flow(PillWidth(name, true));
        if (Pill(name, icon, small: true))
        {
            (query, found) = ("", []);
            ImGui.OpenPopup("add" + name);
        }

        var corner = new Vector2(ImGui.GetItemRectMin().X, ImGui.GetItemRectMax().Y + UI.Draw.Px(4));
        ImGui.SetNextWindowPos(corner, ImGuiCond.Appearing);
        if (width > 0)
            ImGui.SetNextWindowSize(new Vector2(UI.Draw.Px(width), UI.Draw.Px(260)));
        using var pad = Roomy();
        using var popup = ImRaii.Popup("add" + name);
        if (popup)
            draw();
    }

    private static IDisposable Roomy() =>
        ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(8)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)));

    private void Search(bool emotes, Action<string> pick, bool faces = false)
    {
        var fresh = ImGui.IsWindowAppearing();
        if (fresh)
            ImGui.SetKeyboardFocusHere();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        if (ImGui.InputTextWithHint("##find", "Search", ref query, 40) || fresh)
            found =
                emotes ? Emotes()
                : faces ? Plugins()
                : Commands();

        using var list = ImRaii.Child("found", Vector2.Zero, false, ImGuiWindowFlags.NoBackground);
        if (!list)
            return;
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        var clip = new ImGuiListClipper();
        clip.Begin(found.Count, UI.Draw.Px(28));
        CommandEntry? picked = null;
        while (clip.Step())
            for (var i = clip.DisplayStart; i < clip.DisplayEnd; i++)
                if (Picker.Row(plugin, i, found[i].Icon, found[i].Name, found[i].Detail, found[i].From, 28))
                    picked = found[i];
        clip.End();
        if (found.Count == 0)
            ImGui.TextDisabled(
                emotes ? "No emotes match"
                : faces ? "No plugins match"
                : "No commands match"
            );
        if (picked is null)
            return;
        pick(emotes || faces ? picked.Detail : picked.Name + " ");
        ImGui.CloseCurrentPopup();
    }

    private bool Has(string s) => s.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);

    private bool Starts(string s) => s.StartsWith(query.Trim().TrimStart('/'), StringComparison.OrdinalIgnoreCase);

    private List<CommandEntry> Emotes() =>
        plugin
            .Actions.Emotes()
            .Where(e => (Has(e.Name) || Has(e.Command)) && GameActions.Unlocked(e))
            .OrderBy(e => Starts(e.Name) ? 0 : 1)
            .Select(e => new CommandEntry(e.Name, e.Command, true, null, e.Icon))
            .ToList();

    // Each once, by any of its commands.
    private List<CommandEntry> Plugins() =>
        Commands()
            .Where(c => c.From is not null)
            .DistinctBy(c => c.From!.Id)
            .Select(c => c with { Name = c.From!.Name, Detail = c.Name })
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private List<CommandEntry> Commands() =>
        plugin
            .Actions.Commands()
            .Where(e => !e.IsEmote && (Has(e.Name) || Has(e.From?.Name ?? "")) && plugin.Commands.Find(e.Name) is null)
            .OrderBy(e => Starts(e.Name.TrimStart('/')) ? 0 : 1)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .Select(e => e with { Detail = e.From?.Name ?? "" })
            .ToList();

    private void AddLine(CustomCommand c, string line)
    {
        caret = c.Put(line, caret);
        Added();
    }

    private void AddHere(CustomCommand c, string sign)
    {
        var at = Math.Clamp(caret, 0, c.Text.Length);
        c.Text = c.Text.Insert(at, sign);
        caret = at + sign.Length;
        Added();
    }

    private void Added()
    {
        (goTo, typeOn) = (caret, true);
        round++;
        said = "";
        plugin.SaveQuietly();
        ImGui.CloseCurrentPopup();
    }
}
