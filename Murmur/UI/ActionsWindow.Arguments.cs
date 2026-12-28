using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

// Which arguments of a command are behind the arrow of its button.
public sealed partial class ActionsWindow
{
    private string words = "";

    private void ArgumentPill(BarButton b)
    {
        if (b.Tool.Length > 0 || !b.Line.StartsWith('/'))
            return;
        Flow(PillWidth("Its arguments", true));
        if (Pill("Its arguments", FontAwesomeIcon.Terminal, small: true, lit: b.Arguments && plugin.Buttons.TakesArguments(b)))
        {
            // All of them, until some are taken out.
            if (!b.Arguments && b.Without.Count == 0)
                b.Arguments = true;
            words = "";
            plugin.SaveQuietly();
            ImGui.OpenPopup("arguments");
        }

        if (ImGui.IsItemHovered())
            UI.Draw.Tip("What can go after the command");
        ImGui.SetNextWindowSizeConstraints(new Vector2(UI.Draw.Px(280), 0), new Vector2(UI.Draw.Px(280), UI.Draw.Px(360)));
        using var pad = Roomy();
        using var popup = ImRaii.Popup("arguments");
        if (popup)
            ChooseArguments(b);
    }

    private void ChooseArguments(BarButton b)
    {
        var known = plugin.Buttons.Known(b);
        if (known.Count > 0)
        {
            if (Pill("All", FontAwesomeIcon.Check, small: true))
                Keep(_ => true);
            ImGui.SameLine();
            if (Pill("None", FontAwesomeIcon.Times, small: true))
                Keep(_ => false);
        }
        else if (b.Words.Count == 0)
            UI.Draw.Words("This command doesn't list any", plugin.Theme.Dim);

        var room = Math.Min(UI.Draw.Px(210), (known.Count + b.Words.Count) * ImGui.GetFrameHeightWithSpacing());
        if (room > 0)
            using (var list = ImRaii.Child("known", new Vector2(0, room), false, ImGuiWindowFlags.NoBackground))
                if (list)
                    Ticks(b);

        ImGui.SetNextItemWidth(-1);
        if (!ImGui.InputTextWithHint("##words", "Add your own, with commas between", ref words, 2000, ImGuiInputTextFlags.EnterReturnsTrue))
            return;
        BarButtons.AddWords(b, words);
        words = "";
        ImGui.SetKeyboardFocusHere(-1);
        plugin.SaveQuietly();

        void Keep(Func<string, bool> wanted)
        {
            BarButtons.KeepArguments(b, known.Select(s => s.Insert), wanted);
            plugin.SaveQuietly();
        }
    }

    private void Ticks(BarButton b)
    {
        var known = plugin.Buttons.Known(b);
        for (var i = 0; i < known.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            var (s, on) = (known[i], BarButtons.Shows(b, known[i].Insert));
            if (ImGui.Checkbox(UI.Draw.Fit(s.Label, UI.Draw.Px(210)), ref on))
            {
                BarButtons.KeepArguments(b, known.Select(k => k.Insert), k => k == s.Insert ? on : BarButtons.Shows(b, k));
                plugin.SaveQuietly();
            }

            if (ImGui.IsItemHovered() && s.Detail.Length > 0)
                UI.Draw.Tip(s.Detail);
        }

        var side = ImGui.GetFrameHeight();
        foreach (var word in b.Words.ToList())
        {
            using var id = ImRaii.PushId(word);
            if (UI.Draw.IconButton("remove", FontAwesomeIcon.Times, "Remove", side, UI.Draw.Px(10), plugin.Theme.Dim, plugin.Theme.Raise))
            {
                b.Words.Remove(word);
                plugin.SaveQuietly();
            }

            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(UI.Draw.Fit(word, UI.Draw.Px(210)));
        }
    }

    // What it did becomes the first button in it. It keeps its name and looks.
    private void MakeFolder(BarButton b)
    {
        if (b.Name.Length == 0)
            b.Name = plugin.Buttons.Title(b);
        if (b.Icon == 0 && b.Letters.Length == 0 && b.Face.Length == 0)
        {
            if (plugin.Buttons.Picture(b) is null)
                b.Icon = (int)OwnButtons.Icon(b);
            else
                b.Face = b.Line.Trim();
        }

        BarButtons.IntoFolder(Bar, b);
        plugin.SaveQuietly();
    }

    // Behind the arrow it is mostly the same command with something after it.
    private void AddInside(BarButton folder)
    {
        folder.Folder = true;
        var line = folder.Line.Trim();
        var b = BarButtons.Add(Bar, new BarButton { Line = line.StartsWith('/') ? line + " " : "" }, folder);
        Open(b);
        lineTo = b.Line.Length;
    }

    // Left with nothing after the command of the one it is behind.
    private bool Unfinished(BarButton b) =>
        Empty(b)
        || (
            b is { Folder: false, Tool: "", Name: "" }
            && b.Line.EndsWith(' ')
            && BarButtons.FolderOf(Bar, b) is { } folder
            && folder.Line.Trim() == b.Line.Trim()
        );

    // Hides what is in a folder in the list. On the right, before the line itself, so that it gets the click.
    private void Folds(BarButton b)
    {
        if (b.Items.Count == 0)
            return;
        var (from, side) = (ImGui.GetCursorPos(), UI.Draw.Px(22));
        ImGui.SetCursorPos(from + new Vector2(ImGui.GetContentRegionAvail().X - side - UI.Draw.Px(3), UI.Draw.Px(9)));
        if (ImGui.InvisibleButton("fold" + b.Id, new Vector2(side)))
        {
            b.Closed = !b.Closed;
            plugin.SaveQuietly();
        }

        onFold =
            ImGui.IsItemHovered() ? b
            : onFold == b ? null
            : onFold;
        ImGui.SetCursorPos(from);
    }

    private BarButton? onFold;

    private void FoldMark(BarButton b, Vector2 corner)
    {
        if (b.Items.Count == 0)
            return;
        var middle = new Vector2(ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X - UI.Draw.Px(14), corner.Y + UI.Draw.Px(20));
        var icon = b.Closed ? FontAwesomeIcon.ChevronRight : FontAwesomeIcon.ChevronDown;
        UI.Draw.Icon(icon, middle, onFold == b ? plugin.Theme.Ink : plugin.Theme.Dim, UI.Draw.Px(9));
        if (onFold == b)
            UI.Draw.Tip(b.Closed ? "Show what's in it" : "Hide what's in it");
    }
}
