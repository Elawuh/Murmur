using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

// Behind the plus below the tabs: a new tab, or a tell from before.
public sealed partial class ChatWindow
{
    private const int MostClosed = 8;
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
        var closed = plugin
            .Store.Closed.Where(c => Offered(c.Key))
            .OrderByDescending(c => c.Value)
            .Take(MostClosed)
            .Select(c => c.Key)
            .ToList();
        if (closed.Count > 0)
        {
            ImGui.Separator();
            ImGui.TextDisabled("Closed tells");
            foreach (var conv in closed)
                Offer(conv, "");
        }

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

        var rest = older.Where(t => Offered(t.Conv) && !closed.Contains(t.Conv)).ToList();
        if (looking is null && rest.Count == 0)
            return;
        ImGui.Separator();
        ImGui.TextDisabled(looking is null ? "Older tells" : "Looking for older tells…");
        var line = ImGui.GetTextLineHeightWithSpacing();
        if (rest.Count > MostClosed)
        {
            ImGui.SetNextItemWidth(UI.Draw.Px(210));
            ImGui.InputTextWithHint("##find", "Find a name", ref find, 60);
            var words = find.Trim();
            if (words.Length > 0)
                rest.RemoveAll(t => !Names.Of(t.Conv).Contains(words, StringComparison.OrdinalIgnoreCase));
            // The same height while typing, or the menu would jump about.
            using var child = ImRaii.Child("older", new Vector2(UI.Draw.Px(210), line * MostClosed));
            if (!child)
                return;
            var (from, tall) = ((int)(ImGui.GetScrollY() / line), MostClosed + 2);
            for (var i = 0; i < rest.Count; i++)
                if (i < from || i > from + tall)
                    ImGui.Dummy(new Vector2(1, ImGui.GetTextLineHeight()));
                else
                    Offer(rest[i].Conv, LogWindow.DayName(rest[i].Day, DateTime.Today));
            if (rest.Count == 0)
                ImGui.TextDisabled("Nobody by that name");
            return;
        }

        foreach (var (conv, day) in rest)
            Offer(conv, LogWindow.DayName(day, DateTime.Today));
    }

    private void Offer(string conv, string when)
    {
        var at = ImGui.GetCursorScreenPos();
        var name = Convs.ReplyTarget(conv)?.Name ?? "";
        // Beside the scroll bar, if there is one.
        var room = Math.Min(UI.Draw.Px(210), ImGui.GetWindowContentRegionMax().X - ImGui.GetCursorPosX());
        bool hit;
        using (ImRaii.PushColor(ImGuiCol.Text, plugin.Config.NameColours ? plugin.Theme.NameColour(name) : plugin.Theme.Ink))
            hit = UI.Draw.Option(Names.Of(conv), "reopen" + conv, size: new Vector2(room, 0));
        if (when.Length > 0)
        {
            var size = UI.Draw.Size(when, true);
            UI.Draw.Text(
                new Vector2(at.X + room - size.X - UI.Draw.Px(4), at.Y + ((ImGui.GetTextLineHeight() - size.Y) / 2)),
                plugin.Theme.Dim,
                when,
                true
            );
        }

        if (!hit)
            return;
        ImGui.CloseCurrentPopup();
        plugin.Store.Reopen(conv, DateTime.Now);
        Open(conv);
    }
}
