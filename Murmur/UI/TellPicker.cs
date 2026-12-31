using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

// Tells from before, the ones something was said in last first.
public sealed class TellPicker(Plugin plugin)
{
    private const int Recent = 8;
    private Task<Dictionary<string, DateTime>>? looking;
    private List<(string Conv, DateTime Day)> older = [];
    private string find = "";

    public bool Looking => looking is not null;

    public void Ask()
    {
        (find, older) = ("", []);
        var who = plugin.Character;
        looking = plugin.Config.SaveHistory && who.Length > 0 ? Task.Run(() => plugin.History.Tells(who, default)) : null;
    }

    // Without who has a tab somewhere already, or is muted.
    public List<(string Conv, DateTime Day)> All()
    {
        if (looking is { IsCompleted: true } done)
        {
            looking = null;
            if (done.IsCompletedSuccessfully)
                older = [.. done.Result.GroupBy(t => plugin.Renames.Conv(t.Key)).Select(g => (g.Key, g.Max(t => t.Value)))];
            else
                Svc.Log.Error(done.Exception, "Could not look for older tells");
        }

        var there = plugin.Window.Every().Concat(plugin.Config.Popouts).ToHashSet();
        bool Offered(string conv) => Convs.IsTell(conv) && !there.Contains(conv) && !plugin.IsMuted(conv);
        var said = older.Where(t => Offered(t.Conv)).ToDictionary(t => t.Conv, t => t.Day);
        foreach (var (conv, when) in plugin.Store.Closed)
            if (Offered(conv))
                if (plugin.Store.Get(conv) is [.., var m])
                    said[conv] = m.Time > said.GetValueOrDefault(conv) ? m.Time : said[conv];
                else
                    said.TryAdd(conv, when);
        return [.. said.Select(t => (t.Key, t.Value)).OrderByDescending(t => t.Value).ThenBy(t => t.Key, StringComparer.Ordinal)];
    }

    // In a menu that is open.
    public void Draw(List<(string Conv, DateTime Day)> tells, Action<string> pick)
    {
        if (ImGui.IsWindowAppearing())
            find = "";
        if (tells.Count == 0)
        {
            ImGui.TextDisabled(Looking ? "Looking for older tells…" : "No other tells");
            return;
        }

        if (tells.Count > Recent)
        {
            ImGui.SetNextItemWidth(UI.Draw.Px(210));
            ImGui.InputTextWithHint("##find", "Find a name", ref find, 60);
            if (find.Trim() is { Length: > 0 } words)
            {
                // As tall as what it takes the place of, or the menu would jump about.
                Scrolling(
                    tells.Where(t => Names.Full(t.Conv).Contains(words, StringComparison.OrdinalIgnoreCase)).ToList(),
                    Recent + 1,
                    "Nobody by that name",
                    pick
                );
                return;
            }
        }

        foreach (var (conv, day) in tells.Take(Recent))
            Offer(conv, day, pick);
        if (tells.Count <= Recent)
            return;
        using var more = ImRaii.Menu("Older");
        if (more)
            Scrolling(tells[Recent..], Math.Min(tells.Count - Recent, Recent * 2), "", pick);
    }

    private void Scrolling(List<(string Conv, DateTime Day)> tells, int rows, string empty, Action<string> pick)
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
                Offer(tells[i].Conv, tells[i].Day, pick);
        if (tells.Count == 0)
            ImGui.TextDisabled(empty);
    }

    private void Offer(string conv, DateTime day, Action<string> pick)
    {
        var when =
            day > DateTime.Today
                ? day.ToString(plugin.Config.Clock24 ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture)
                : LogWindow.DayName(day.Date, DateTime.Today);
        var at = ImGui.GetCursorScreenPos();
        var name = Convs.ReplyTarget(conv)?.Name ?? "";
        // Beside the scroll bar, if there is one.
        var room = Math.Min(UI.Draw.Px(210), ImGui.GetWindowContentRegionMax().X - ImGui.GetCursorPosX());
        bool hit;
        using (ImRaii.PushColor(ImGuiCol.Text, plugin.Config.NameColours ? plugin.Theme.NameColour(name) : plugin.Theme.Ink))
            hit = UI.Draw.Option(Names.Of(conv), "reopen" + conv, size: new Vector2(room, 0));
        var size = UI.Draw.Size(when, true);
        UI.Draw.Text(
            new Vector2(at.X + room - size.X - UI.Draw.Px(4), UI.Draw.Top(at.Y + (ImGui.GetTextLineHeight() / 2) + UI.Draw.Low(), true)),
            plugin.Theme.Dim,
            when,
            true
        );

        if (!hit)
            return;
        ImGui.CloseCurrentPopup();
        plugin.Store.Reopen(conv, DateTime.Now);
        pick(conv);
    }
}
