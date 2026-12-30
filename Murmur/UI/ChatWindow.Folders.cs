using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class ChatWindow
{
    private string folderName = "";

    // In front of its tabs, or instead of them while it is closed.
    private void FolderButton(TabFolder folder, List<string> inside, float side)
    {
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var at = ImGui.GetCursorScreenPos();
        middles[folder.Key()] = at.Y + (side / 2);
        if (ImGui.InvisibleButton(folder.Key(), new Vector2(side)))
        {
            var there = View == folder.Key() && !Search.Finding;
            folder.Folded = there && !folder.Folded;
            Open(folder.Key());
            plugin.Save();
        }

        var hover = ImGui.IsItemHovered() && !onArrow;
        var closed = folder.Folded;
        if (hover)
            UI.Draw.Tip(FolderTip(folder, inside));
        FolderOptions(folder);
        var into = plugin.Panels.Into == folder;
        if (!closed && inside.Count > 0)
            // Holds its tabs together.
            dl.AddRectFilled(at, at + new Vector2(side, side * (inside.Count + 1)), Theme.Alpha(t.Ink, 0.07f * fade), UI.Draw.Px(8));
        if (hover || into || ((View == folder.Key() || (closed && inside.Contains(View))) && !Search.Finding))
            dl.AddRectFilled(
                at,
                at + new Vector2(side),
                into ? Theme.Alpha(t.Accent, 0.4f * fade) : Theme.Alpha(t.Raise, (hover ? 0.6f : 1) * fade),
                UI.Draw.Px(8)
            );
        var flash = closed && inside.Exists(plugin.Flashes);
        if (flash)
            Theme.Soft(dl, at, at + new Vector2(side), t.Blink(true), UI.Draw.Px(8));
        FolderFace(plugin, folder, at, side, fade, flash);
        if (closed)
            Badge(plugin, inside.Sum(plugin.Unseen), flash, at, side);
    }

    public static string FolderTip(TabFolder folder, List<string> inside) =>
        folder.Name + "\n" + (inside.Count == 1 ? "1 tab" : $"{inside.Count} tabs");

    public static void FolderFace(Plugin plugin, TabFolder folder, Vector2 at, float side, float alpha, bool flash)
    {
        var t = plugin.Theme;
        var middle = at + new Vector2(side / 2);
        var own = folder.Icon != 0;
        var colour =
            folder.Colour != 0 ? folder.Colour
            : folder.Id == Convs.Tells ? t.Colour(Convs.AnyTell)
            : t.Dim;
        UI.Draw.Icon(
            own ? (FontAwesomeIcon)folder.Icon : FontAwesomeIcon.Folder,
            middle,
            Theme.Alpha(flash ? t.On : colour, alpha),
            UI.Draw.Px(own ? 14 : 17)
        );
        // Which one it is.
        if (!own && folder.Name.Length > 0)
            UI.Draw.Centred(
                at + new Vector2(0, UI.Draw.Px(1)),
                new Vector2(side),
                Theme.Alpha(
                    flash ? t.Accent
                        : folder.Colour != 0 ? Theme.InkOn(colour)
                        : t.Side,
                    alpha
                ),
                System.Globalization.StringInfo.GetNextTextElement(folder.Name).ToUpperInvariant(),
                true
            );
    }

    // Which folder a tab is in, in its menu.
    public void FolderMenu(string conv)
    {
        using var menu = ImRaii.Menu("Folder");
        if (!menu)
            return;
        var folders = plugin.Config.Folders;
        var now = TabFolders.Of(folders, conv);
        foreach (var f in folders.ToList())
        {
            using var id = ImRaii.PushId(f.Id);
            if (!ImGui.MenuItem(f.Name, "", f == now))
                continue;
            TabFolders.Put(folders, f == now ? null : f, conv);
            TabFolders.Tidy(folders);
            plugin.Save();
        }

        ImGui.SetNextItemWidth(UI.Draw.Px(130));
        var done = ImGui.InputTextWithHint("##new", "New folder", ref folderName, 24, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        done |= ImGui.Button("Add");
        if (!done || folderName.Trim() is not { Length: > 0 } name)
            return;
        folderName = "";
        NewFolder(name, conv);
        ImGui.CloseCurrentPopup();
    }

    private void IconMenu(TabFolder folder)
    {
        using var menu = ImRaii.Menu("Icon");
        if (!menu)
            return;
        var side = UI.Draw.Px(24);
        for (var i = -1; i < SettingsWindow.Icons.Length; i++)
        {
            var icon = i < 0 ? FontAwesomeIcon.None : SettingsWindow.Icons[i];
            if (i >= 0 && (i + 1) % 8 > 0)
                ImGui.SameLine(0, UI.Draw.Px(2));
            using var id = ImRaii.PushId(i);
            var at = ImGui.GetCursorScreenPos();
            var on = folder.Icon == (int)icon;
            var picked = ImGui.InvisibleButton("icon", new Vector2(side));
            if (on || ImGui.IsItemHovered())
                ImGui
                    .GetWindowDrawList()
                    .AddRectFilled(at, at + new Vector2(side), on ? plugin.Theme.Accent : plugin.Theme.Raise, UI.Draw.Px(6));
            if (i < 0 && ImGui.IsItemHovered())
                UI.Draw.Tip("Its first letter");
            UI.Draw.Icon(
                i < 0 ? FontAwesomeIcon.Folder : icon,
                at + new Vector2(side / 2),
                on ? plugin.Theme.On : plugin.Theme.Ink,
                UI.Draw.Px(12)
            );
            if (!picked)
                continue;
            folder.Icon = (int)icon;
            plugin.Save();
        }
    }

    private void ColourMenu(TabFolder folder)
    {
        using var menu = ImRaii.Menu("Colour");
        if (!menu)
            return;
        for (var i = 0; i < plugin.Theme.NameSet.Count; i++)
        {
            var c = plugin.Theme.NameSet[i];
            if (i % 8 > 0)
                ImGui.SameLine(0, UI.Draw.Px(3));
            if (
                ImGui.ColorButton(
                    "##c" + i,
                    ImGui.ColorConvertU32ToFloat4(c),
                    ImGuiColorEditFlags.NoTooltip | (c == folder.Colour ? ImGuiColorEditFlags.None : ImGuiColorEditFlags.NoBorder),
                    new Vector2(UI.Draw.Px(22))
                )
            )
            {
                folder.Colour = c;
                plugin.Save();
            }
        }

        var now = folder.Colour != 0 ? folder.Colour : plugin.Theme.Dim;
        if (Colours.Edit("Pick any colour…", ref now, out var done))
            folder.Colour = now;
        if (done)
            plugin.Save();
        if (folder.Colour != 0 && ImGui.Selectable("No colour"))
        {
            folder.Colour = 0;
            plugin.Save();
        }
    }

    // Right-click on the folder itself.
    public void FolderOptions(TabFolder folder)
    {
        using var pad = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(8)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(4)));
        using var menu = ImRaii.ContextPopupItem("options" + folder.Key());
        if (!menu)
            return;
        ImGui.SetNextItemWidth(UI.Draw.Px(140));
        ImGui.InputTextWithHint("##name", "Name", ref folder.Name, 24);
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
        if (ImGui.Selectable(folder.Folded ? "Show its tabs" : "Hide its tabs"))
        {
            folder.Folded = !folder.Folded;
            plugin.Save();
        }

        IconMenu(folder);
        ColourMenu(folder);
        if (!ImGui.Selectable("Remove folder"))
            return;
        // Its tabs stay. Not now: they are being drawn.
        Svc.Framework.RunOnTick(() =>
        {
            if (folder.Id == Convs.Tells)
                plugin.Config.TellFolder = false;
            plugin.Config.Folders.Remove(folder);
            plugin.Config.TabOrder.Remove(folder.Key());
            plugin.Save();
        });
    }
}
