using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

// Behind the plus below the tabs: a new tab, or a tell from before.
public sealed partial class ChatWindow
{
    private const int Recent = 8;
    private Task<Dictionary<string, DateTime>>? looking;
    private List<(string Conv, DateTime Day)> older = [];
    private string find = "";

    private void AskNew()
    {
        (popup, find, older) = ("new", "", []);
        var who = plugin.Character;
        looking = plugin.Config.SaveHistory && who.Length > 0 ? Task.Run(() => plugin.History.Tells(who, default)) : null;
    }

    private void NewMenu()
    {
        if (ImGui.Selectable("Make your own tab"))
            plugin.Settings.NewTab();
        if (plugin.HidesTells)
            return;
        // Nobody who has a tab already, or who is muted.
        var there = Every().ToHashSet();
        bool Offered(string conv) => Convs.IsTell(conv) && !there.Contains(conv) && !plugin.IsMuted(conv);
        var closed = plugin.Store.Closed.Where(c => Offered(c.Key)).OrderByDescending(c => c.Value).Select(c => (c.Key, c.Value)).ToList();
        if (looking is { IsCompleted: true } done)
        {
            looking = null;
            if (done.IsCompletedSuccessfully)
                older =
                [
                    .. done
                        .Result.GroupBy(t => plugin.Renames.Conv(t.Key))
                        .Select(g => (g.Key, g.Max(t => t.Value)))
                        .OrderByDescending(t => t.Item2)
                        .ThenBy(t => t.Key, StringComparer.Ordinal),
                ];
            else
                Svc.Log.Error(done.Exception, "Could not look for older tells");
        }

        var all = closed.Concat(older.Where(t => Offered(t.Conv) && !plugin.Store.Closed.ContainsKey(t.Conv))).ToList();
        if (looking is not null || all.Count > 0)
            TellMenu(all);
    }

    // The ones closed last come first, then by when something was said.
    private void TellMenu(List<(string Conv, DateTime Day)> tells)
    {
        using var menu = ImRaii.Menu("Tells", tells.Count > 0);
        if (!menu)
            return;
        if (ImGui.IsWindowAppearing())
            find = "";
        if (tells.Count > Recent)
        {
            ImGui.SetNextItemWidth(UI.Draw.Px(210));
            ImGui.InputTextWithHint("##find", "Find a name", ref find, 60);
            if (find.Trim() is { Length: > 0 } words)
            {
                // As tall as what it takes the place of, or the menu would jump about.
                TellList(
                    tells.Where(t => Names.Of(t.Conv).Contains(words, StringComparison.OrdinalIgnoreCase)).ToList(),
                    Recent + 1,
                    "Nobody by that name"
                );
                return;
            }
        }

        foreach (var (conv, day) in tells.Take(Recent))
            Offer(conv, day);
        if (tells.Count <= Recent)
            return;
        using var more = ImRaii.Menu("Older");
        if (more)
            TellList(tells[Recent..], Math.Min(tells.Count - Recent, Recent * 2), "");
    }

    private void TellList(List<(string Conv, DateTime Day)> tells, int rows, string empty)
    {
        var line = ImGui.GetTextLineHeightWithSpacing();
        using var child = ImRaii.Child("tells", new Vector2(UI.Draw.Px(210), line * rows));
        if (!child)
            return;
        var from = (int)(ImGui.GetScrollY() / line);
        for (var i = 0; i < tells.Count; i++)
            if (i < from || i > from + rows + 2)
                ImGui.Dummy(new Vector2(1, ImGui.GetTextLineHeight()));
            else
                Offer(tells[i].Conv, tells[i].Day);
        if (tells.Count == 0)
            ImGui.TextDisabled(empty);
    }

    private void Offer(string conv, DateTime day)
    {
        var when = LogWindow.DayName(day.Date, DateTime.Today);
        var at = ImGui.GetCursorScreenPos();
        var name = Convs.ReplyTarget(conv)?.Name ?? "";
        // Beside the scroll bar, if there is one.
        var room = Math.Min(UI.Draw.Px(210), ImGui.GetWindowContentRegionMax().X - ImGui.GetCursorPosX());
        bool hit;
        using (ImRaii.PushColor(ImGuiCol.Text, plugin.Config.NameColours ? plugin.Theme.NameColour(name) : plugin.Theme.Ink))
            hit = UI.Draw.Option(Names.Of(conv), "reopen" + conv, size: new Vector2(room, 0));
        var size = UI.Draw.Size(when, true);
        UI.Draw.Text(
            new Vector2(at.X + room - size.X - UI.Draw.Px(4), at.Y + ((ImGui.GetTextLineHeight() - size.Y) / 2)),
            plugin.Theme.Dim,
            when,
            true
        );

        if (!hit)
            return;
        ImGui.CloseCurrentPopup();
        plugin.Store.Reopen(conv, DateTime.Now);
        Open(conv);
    }
}
