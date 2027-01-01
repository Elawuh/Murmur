using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

// Folders for actions and macros.
public sealed partial class ActionsWindow
{
    private ActionFolder? folder;
    private CustomCommand? asked;

    private List<ActionFolder> AllFolders => plugin.Config.ActionFolders;
    private List<ActionFolder> Folders => AllFolders.Where(f => f.Macro == (page == Page.Macros)).ToList();

    private ActionFolder? Of(CustomCommand c) => ActionFolders.Of(AllFolders, c);

    private static string Title(ActionFolder f) => f.Name.Trim().Length == 0 ? "New folder" : f.Name;

    private string About(ActionFolder f)
    {
        var what = f.Macro ? "macro" : "action";
        return All.Count(c => Of(c) == f) switch
        {
            0 => "Empty folder",
            1 => "1 " + what,
            var n => $"{n} {what}s",
        };
    }

    // The one that is open, or that the open one is in.
    private ActionFolder? Here => folder ?? (open is { } c ? Of(c) : null);

    private void Pick(ActionFolder f)
    {
        Pick((CustomCommand?)null);
        folder = f;
    }

    private void FolderPill(float wide)
    {
        if (!Pill("New folder", FontAwesomeIcon.FolderPlus, wide: wide))
            return;
        Pick(ActionFolders.Add(AllFolders, page == Page.Macros));
        nameIt = true;
        plugin.SaveQuietly();
    }

    private void Foldered()
    {
        foreach (var f in Folders)
        {
            var corner = ImGui.GetCursorScreenPos();
            var full = All.Exists(c => Of(c) == f);
            if (full)
                Folds(f.Id, () => f.Closed = !f.Closed);
            var hit = Entry(
                f.Id,
                Title(f),
                About(f),
                f == folder,
                0,
                (at, size) => UI.Draw.Icon(FontAwesomeIcon.Folder, at, plugin.Theme.Ink, size * 0.72f),
                "",
                full ? UI.Draw.Px(20) : 0
            );
            if (hit && shifting is null && lifted is null)
                Pick(f);
            Shift(f, corner);
            if (full)
                FoldMark(f.Id, f.Closed, corner);
            if (f.Closed)
                continue;
            foreach (var c in Listed.Where(c => Of(c) == f).ToList())
                Row(c, UI.Draw.Px(14));
        }

        foreach (var c in Listed.Where(c => Of(c) is null).ToList())
            Row(c, 0);
        MoveMenu();
        Shifted();
    }

    private void Row(CustomCommand c, float indent)
    {
        var corner = ImGui.GetCursorScreenPos() + new Vector2(indent, 0);
        var hit = Entry(
            All.IndexOf(c).ToString(),
            c.Title,
            Does(c),
            c == open,
            indent,
            (at, size) => Face(c, at, size),
            c.Lines().Find(plugin.Commands.Missing) ?? ""
        );
        if (hit && shifting is null)
            Pick(c);
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            asked = c;
        Shift(c, corner);
    }

    private void MoveMenu()
    {
        if (asked is { } one && ImGui.IsMouseReleased(ImGuiMouseButton.Right))
        {
            Pick(one);
            asked = null;
            ImGui.OpenPopup("move");
        }

        using var pad = Roomy();
        using var popup = ImRaii.Popup("move");
        if (!popup || open is not { } c)
            return;
        UI.Draw.Words("Folder", plugin.Theme.Dim);
        foreach (var f in Folders)
            if (UI.Draw.Option(Title(f), f.Id, Of(c) == f))
                To(f);
        if (UI.Draw.Option("None", "none", Of(c) is null))
            To(null);
        if (!ImGui.Selectable("New folder…"))
            return;
        var made = ActionFolders.Add(AllFolders, c.Macro);
        To(made);
        Pick(made);
        nameIt = true;

        void To(ActionFolder? f)
        {
            if (f != Of(c))
                ActionFolders.Put(All, c, f);
            f?.Closed = false;
            plugin.SaveQuietly();
        }
    }

    private void Edit(ActionFolder f)
    {
        Head(
            (at, size) => UI.Draw.Icon(FontAwesomeIcon.Folder, at, plugin.Theme.Ink, size * 0.72f),
            null,
            () =>
            {
                ImGui.InputTextWithHint("##name", "Name", ref f.Name, 24);
                Saved();
            },
            false,
            About(f),
            false
        );

        Title("What's in it");
        using (var list = ImRaii.Child("page", new Vector2(0, -UI.Draw.Px(36)), false, ImGuiWindowFlags.NoBackground))
            if (list)
                foreach (var c in Listed.ToList())
                {
                    using var id = ImRaii.PushId(All.IndexOf(c));
                    var (now, here) = (Of(c), Of(c) == f);
                    if (ImGui.Checkbox(c.Title, ref here))
                    {
                        ActionFolders.Put(All, c, here ? f : null);
                        plugin.SaveQuietly();
                    }

                    if (now is null || now == f)
                        continue;
                    ImGui.SameLine();
                    ImGui.TextDisabled("in " + Title(now));
                }

        if (!Delete("Delete, and keep what's in it?"))
            return;
        ActionFolders.Remove(AllFolders, All, f);
        Pick(Listed.FirstOrDefault());
        plugin.SaveQuietly();
    }
}
