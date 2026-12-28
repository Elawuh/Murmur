using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

// Giving an action, a macro or a button to someone as text, and adding what they gave.
public sealed partial class ActionsWindow
{
    private Shared? given;

    private bool CanShare => page == Page.Buttons ? button is { Tool: "" } b && !Empty(b) : open is { } c && c.Lines().Count > 0;

    private void ShareButton(float side)
    {
        if (
            UI.Draw.IconButton(
                "share",
                FontAwesomeIcon.ShareAlt,
                "Copy to share",
                side,
                UI.Draw.Px(11),
                plugin.Theme.Dim,
                plugin.Theme.Raise
            )
        )
        {
            UI.Draw.Copy(Share().Write());
            ImGui.OpenPopup("shared");
        }

        using var pad = Roomy();
        using var popup = ImRaii.Popup("shared");
        if (popup)
            UI.Draw.Words("Copied. Paste it to someone,\nthey add it with the arrow at the bottom left.");
    }

    // Along with the actions its buttons run.
    private Shared Share()
    {
        var all = new Shared();
        if (page == Page.Buttons)
        {
            all.Buttons.Add(button!);
            all.Actions.AddRange(all.Lines.Select(plugin.Commands.Find).OfType<CustomCommand>().Distinct().ToList());
        }
        else
            all.Actions.Add(open!);
        foreach (var line in all.Lines.ToList())
            if (CustomCommands.PluginOf(line) is { } from)
                all.From[line.Split(' ')[0]] = from;
        return all;
    }

    private void AddShared(float side)
    {
        if (
            UI.Draw.IconButton(
                "import",
                FontAwesomeIcon.FileImport,
                "Add a copied one",
                side,
                UI.Draw.Px(12),
                plugin.Theme.Ink,
                plugin.Theme.Raise
            )
        )
        {
            given = Shared.Read(UI.Draw.Paste());
            ImGui.OpenPopup("given");
        }

        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(UI.Draw.Px(380), UI.Draw.Px(400)));
        using var pad = Roomy();
        using var popup = ImRaii.Popup("given");
        if (!popup)
            return;
        if (given is not { } all)
        {
            UI.Draw.Words("Copy what someone shared first,\nthen click this again.");
            return;
        }

        UI.Draw.Words("This adds", plugin.Theme.Dim);
        Listing(all);
        if (Pill("Add", FontAwesomeIcon.Plus, true))
        {
            Take(all);
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (Pill("Cancel", FontAwesomeIcon.Times))
            ImGui.CloseCurrentPopup();
    }

    private void Take(Shared all)
    {
        given = null;
        all.AddTo(All, Bar);
        if (all.Buttons.FirstOrDefault() is { } first)
            Open(first);
        else
            Open(All.Find(c => all.Actions.Exists(a => a.Macro == c.Macro && a.Name == c.Name && a.Text == c.Text)));
        plugin.SaveQuietly();
    }

    // Everything that would run, as it is somebody else's.
    private void Listing(Shared all)
    {
        var rows = new List<(string Name, string Line, int Deep)>();
        foreach (var b in all.Buttons)
            Walk(b, 0);
        foreach (var a in all.Actions)
        {
            rows.Add((a.Macro ? $"{a.Name} (macro)" : "/" + a.Name, "", 0));
            rows.AddRange(a.Lines().Select(l => ("", l, 1)));
        }

        var each = ImGui.GetTextLineHeight() + UI.Draw.Px(4);
        var size = new Vector2(UI.Draw.Px(340), Math.Min(UI.Draw.Px(260), rows.Count * each) + UI.Draw.Px(4));
        using var list = ImRaii.Child("listing", size, false, ImGuiWindowFlags.NoBackground);
        if (!list)
            return;
        var wide = ImGui.GetContentRegionAvail().X;
        foreach (var (name, line, deep) in rows)
        {
            var at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(wide, each - ImGui.GetStyle().ItemSpacing.Y));
            var (x, end) = (at.X + UI.Draw.Px(14 * deep), at.X + wide);
            // One of the actions that come along isn't here yet.
            var word = line.Split(' ')[0];
            var gone = plugin.Commands.Missing(line) && !all.Actions.Exists(a => !a.Macro && word == "/" + a.Name);
            if (gone)
            {
                end -= UI.Draw.Px(20);
                Warn(line, new Vector2(end + UI.Draw.Px(12), at.Y + (each / 2)), all.From.GetValueOrDefault(word));
            }

            var shown = UI.Draw.Fit(name, end - x);
            UI.Draw.Text(new Vector2(x, at.Y), plugin.Theme.Ink, shown);
            if (shown.Length > 0)
                x += UI.Draw.Size(shown).X + UI.Draw.Px(8);
            var note = gone && all.From.TryGetValue(word, out var from) ? $"{line}   needs {from}" : line;
            UI.Draw.Text(new Vector2(x, at.Y), plugin.Theme.Dim, UI.Draw.Fit(note, end - x));
        }

        void Walk(BarButton b, int deep)
        {
            var title = plugin.Buttons.Title(b);
            rows.Add((title == b.Line ? "" : title, b.Line, deep));
            foreach (var i in b.Items)
                Walk(i, deep + 1);
        }
    }
}
