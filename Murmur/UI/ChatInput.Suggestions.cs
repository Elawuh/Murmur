using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;
using Murmur.Text;

namespace Murmur.UI;

public sealed partial class ChatInput
{
    private void CloseList()
    {
        list = Completer.Result.None;
        selected = -1;
        asked = false;
        closed = true;
        listFor = text[..Math.Clamp(caret, 0, text.Length)];
    }

    private void Suggest()
    {
        var head = text[..Math.Clamp(caret, 0, text.Length)];
        if (head != listFor)
        {
            if (head.Length == 0 && text.Length == 0 && listFor.Length > 0 && listFor != "\0")
                asked = false;
            listFor = head;
            closed = false;
            var keep = selected >= 0 && selected < list.Items.Count ? list.Items[selected] : null;
            list = asked || plugin.Config.Suggests ? Find(head) : Completer.Result.None;
            if (list.Items.Count == 0)
                asked = false;
            if (!asked && list.Items is [var only] && only.Insert.Trim() == head[list.Start..])
                list = Completer.Result.None;
            selected = keep is null ? -1 : list.Items.ToList().IndexOf(keep);
        }

        if (tab != 0)
        {
            if (list.Items.Count > 0)
                Accept(Math.Max(0, selected));
            else
            {
                asked = true;
                closed = false;
                list = Find(head);
                // Asked for, so Enter takes the first one. A list that opens by itself leaves Enter for sending.
                selected = 0;
                if (list.Items.Count == 1)
                    Accept(0);
                else if (list.Items.Count == 0)
                    (asked, selected) = (false, -1);
            }

            return;
        }

        if (move != 0)
        {
            if (list.Items.Count > 0)
                selected = selected < 0 ? (move > 0 ? 0 : list.Items.Count - 1) : (selected + move + list.Items.Count) % list.Items.Count;
            else
                Recall(move);
            return;
        }

        var pick = numbered;
        numbered = -1;
        if (closed || list.Items.Count == 0)
            return;
        if (ImGui.GetIO().KeyCtrl)
            for (var i = 0; i < 10; i++)
                if (ImGui.IsKeyPressed(ImGuiKey.Key0 + i, false) || ImGui.IsKeyPressed(ImGuiKey.Keypad0 + i, false))
                    pick = (i + 9) % 10;
        Accept(pick);
    }

    // A number picks what has it in the list, instead of being typed. Not one that belongs there, as in /ls1.
    private int numbered = -1;

    private bool PicksOne(char c)
    {
        if (c is < '0' or > '9' || plugin.Config.CtrlNumbers || closed || numbered >= 0)
            return false;
        var (i, head) = ((c - '0' + 9) % 10, text[..Math.Clamp(caret, 0, text.Length)]);
        if (i >= list.Items.Count || head != listFor || Continues(head + c))
            return false;
        // A ward and plot, or a command that takes a number here.
        if (Trips.After(head) is > 0 and var from && head[from..].Contains(' '))
            return false;
        var typed = head[Math.Clamp(list.Start, 0, head.Length)..];
        if (list.Items.Any(s => s.Insert.EndsWith(' ') && typed.StartsWith(s.Insert, StringComparison.OrdinalIgnoreCase)))
            return false;
        numbered = i;
        return true;
    }

    private bool Continues(string head)
    {
        var next = Find(head);
        var typed = head[Math.Clamp(next.Start, 0, head.Length)..];
        return typed.Length > 1
            && next.Items.Any(s =>
                s.Insert.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
                || s.Label.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
            );
    }

    // Emotes you don't have say which plugin plays them, and <t> who it is now.
    private Completer.Result Find(string head)
    {
        Abilities.Ahead(head);
        var found = completer.Find(head, asked);
        if (found.Items is [{ Kind: SuggestKind.Placeholder }, ..])
            return found with
            {
                Items =
                [
                    .. found.Items.Select(s =>
                        Placeholders.IsSomeone(s.Label) && NameFor(s.Label) is { Length: > 0 } name
                            ? s with
                            {
                                Detail = $"{Names.Mask.Name(name)} · {s.Detail}",
                            }
                            : s
                    ),
                ],
            };
        if (found.Items.All(s => s.Kind != SuggestKind.Emote) || GameActions.Bypass is not { } plays)
            return found;
        return found with
        {
            Items =
            [
                .. found.Items.Select(s =>
                    s.Kind == SuggestKind.Emote && plugin.Actions.EmoteOf(s.Label) is { } e && !GameActions.Unlocked(e)
                        ? s with
                        {
                            From = plays,
                        }
                        : s
                ),
            ],
        };
    }

    // For boxes elsewhere.
    public Completer.Result Offer(string head) => Find(head);

    private void Accept(int i)
    {
        if (i < 0 || i >= list.Items.Count)
            return;
        var s = list.Items[i];
        var at = Math.Clamp(caret, 0, text.Length);
        var start = Math.Clamp(list.Start, 0, at);
        var tail = text[at..];
        if (s.Insert.EndsWith("\" ") && tail.StartsWith('"'))
            tail = tail[1..];
        var insert = s.Insert.EndsWith(' ') && tail.StartsWith(' ') ? s.Insert[..^1] : s.Insert;
        SetText(text[..start] + insert + tail, start + insert.Length);
        var wanted = asked;
        CloseList();
        if (!SwitchChannel())
            GoOn(wanted);
    }

    // A command that takes more shows what can come next, as it does when it is typed.
    private void GoOn(bool wanted)
    {
        var head = text[..Math.Clamp(caret, 0, text.Length)];
        if (!text.StartsWith('/') || !head.EndsWith(' ') || !(wanted || plugin.Config.Suggests))
            return;
        var next = Find(head);
        if (next.Items.Count > 0 && next.Start == head.Length)
            (list, asked, closed) = (next, wanted, false);
    }

    private void Recall(int dir)
    {
        if (sentLines.Count == 0 || (historyAt < 0 && tall))
            return;
        if (historyAt < 0)
            unsent = text;
        var next = historyAt < 0 ? (dir < 0 ? sentLines.Count - 1 : -1) : historyAt + dir;
        if (next < 0 && historyAt < 0)
            return;
        next = Math.Max(0, next);
        var s = next >= sentLines.Count ? unsent : sentLines[next];
        SetText(s, s.Length);
        historyAt = next >= sentLines.Count ? -1 : next;
        partsSent = 0;
        CloseList();
    }

    private void LookForMods()
    {
        if (list.Items.All(s => s.Kind != SuggestKind.Emote))
            return;
        var mods = plugin.ModdedEmotes;
        mods.Take();
        using (plugin.Cost.Slow("modded emotes"))
            mods.Look(plugin.Config.ModdedEmotes, true);
        mods.See(Postures.Now());
    }

    // Which emote each command is, so that it isn't looked up every frame.
    private readonly Dictionary<string, uint> emoteIds = [];

    private ModdedEmotes.Seen? ModsOf(Suggestion s)
    {
        if (s.Kind != SuggestKind.Emote || !plugin.Config.ModdedEmotes)
            return null;
        if (!emoteIds.TryGetValue(s.Label, out var id) && plugin.Actions.EmoteOf(s.Label) is { } e)
            emoteIds[s.Label] = id = e.Id;
        return plugin.ModdedEmotes.Of(id);
    }

    private void RowTip(int i, ModdedEmotes.Seen? mods)
    {
        var key = i < 10 ? (plugin.Config.CtrlNumbers ? "Ctrl+" : "Press ") + ((i + 1) % 10) : "";
        if (key.Length > 0 || mods is not null)
            UI.Draw.Tip(key, mods is null ? null : () => Picker.Tell(plugin, mods));
    }

    private void DrawList(float width)
    {
        LookForMods();
        var t = plugin.Theme;
        var rh = RowHeight;
        var shown = Math.Min(Rows, list.Items.Count);
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero))
        using (var c = ImRaii.Child("suggest", new Vector2(width, (shown * rh) + UI.Draw.Px(4)), false, ImGuiWindowFlags.NoBackground))
        {
            if (c)
            {
                var dl = ImGui.GetWindowDrawList();
                var w = ImGui.GetContentRegionAvail().X;
                var icons = list.Items.Any(s => s.From is not null || s.Icon != 0);
                for (var i = 0; i < list.Items.Count; i++)
                {
                    var s = list.Items[i];
                    var at = ImGui.GetCursorScreenPos();
                    // Acts on press, not release: the text box loses focus on press and would close the list first.
                    ImGui.Dummy(new Vector2(w, rh));
                    if (!ImGui.IsItemVisible())
                        continue;
                    var hover = ImGui.IsMouseHoveringRect(at, at + new Vector2(w, rh)) && ImGui.IsWindowHovered();
                    // Only what Enter would take is lit.
                    if (i == selected || hover)
                        dl.AddRectFilled(at, at + new Vector2(w, rh), t.Raise, UI.Draw.Px(6));
                    if (i == selected && move != 0)
                        ImGui.SetScrollHereY(0.5f);
                    if (hover && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                    {
                        Accept(i);
                        Focus();
                        break;
                    }

                    var mods = ModsOf(s);
                    if (hover)
                        RowTip(i, mods);
                    var y = at.Y + ((rh - ImGui.GetTextLineHeight()) / 2);
                    if (i < 10)
                        UI.Draw.Text(
                            new Vector2(at.X + UI.Draw.Px(6), y + UI.Draw.Px(1)),
                            !plugin.Config.CtrlNumbers || ImGui.GetIO().KeyCtrl ? t.Accent : Theme.Alpha(t.Dim, 0.8f),
                            ((i + 1) % 10).ToString(),
                            true
                        );
                    var x = at.X + UI.Draw.Px(22);
                    var secret = s.Kind is SuggestKind.Player or SuggestKind.Address && Names.Mask.On;
                    var label = secret ? Names.Mask.Name(s.Label) : s.Label;
                    if (s.Kind == SuggestKind.Emoji)
                    {
                        var e = MathF.Round(ImGui.GetTextLineHeight() * 1.1f);
                        if (plugin.EmojiArt.Get(s.Label, e) is { } tex)
                            dl.AddImage(tex.Handle, new Vector2(x, at.Y + ((rh - e) / 2)), new Vector2(x + e, at.Y + ((rh + e) / 2)));
                        x += e + UI.Draw.Px(6);
                        label = s.Detail;
                    }

                    if (icons)
                    {
                        var e = MathF.Round(ImGui.GetTextLineHeight() * 1.1f);
                        var corner = new Vector2(x, MathF.Round(at.Y + ((rh - e) / 2)));
                        if (s.Icon != 0)
                            UI.Draw.GameIcon(s.Icon, corner, new Vector2(e));
                        else if (s.From is { } from)
                            PluginFace.Draw(plugin, from, corner, e);
                        x += e + UI.Draw.Px(6);
                    }

                    var kind = i == 0 && selected < 0 ? "Tab · " + Kind(s.Kind) : Kind(s.Kind);
                    var kw = UI.Draw.Size(kind, true).X;
                    var room = at.X + w - kw - UI.Draw.Px(16) - x;
                    label = UI.Draw.Fit(label, room);
                    UI.Draw.Text(new Vector2(x, y), t.Ink, label);
                    var used = UI.Draw.Size(label).X + UI.Draw.Px(8);
                    if (mods is not null && room - used > UI.Draw.Px(12))
                    {
                        Picker.Modded(plugin, new Vector2(x + used + UI.Draw.Px(4), MathF.Round(y) + UI.Draw.Halfway("H")), mods.Applies);
                        used += UI.Draw.Px(18);
                    }

                    if (s.Kept && room - used > UI.Draw.Px(12))
                    {
                        Picker.Star(plugin, new Vector2(x + used + UI.Draw.Px(4), MathF.Round(y) + UI.Draw.Halfway("H")));
                        used += UI.Draw.Px(16);
                    }

                    if (s.From is { } owner && room - used > UI.Draw.Px(24))
                    {
                        var name = UI.Draw.Fit(owner.Name, room - used, true);
                        UI.Draw.Text(new Vector2(x + used, y + UI.Draw.Px(1)), plugin.Theme.PluginColour(owner.Name), name, true);
                        used += UI.Draw.Size(name, true).X + UI.Draw.Px(8);
                    }

                    if (s.Kind != SuggestKind.Emoji && !secret && s.Detail.Length > 0 && room - used > UI.Draw.Px(40))
                        UI.Draw.Text(new Vector2(x + used, y + UI.Draw.Px(1)), t.Dim, UI.Draw.Fit(s.Detail, room - used, true), true);
                    UI.Draw.Text(new Vector2(at.X + w - kw - UI.Draw.Px(6), y + UI.Draw.Px(1)), KindColour(s.Kind), kind, true);
                }
            }
        }

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + UI.Draw.Px(2));
    }

    private static string Kind(SuggestKind k) =>
        k switch
        {
            SuggestKind.Phrase => "phrase",
            SuggestKind.Command => "command",
            SuggestKind.Emote => "emote",
            SuggestKind.Emoji => "emoji",
            SuggestKind.Player => "player",
            SuggestKind.Shortcut => "shortcut",
            SuggestKind.World => "world",
            SuggestKind.Place => "place",
            SuggestKind.Address => "address",
            SuggestKind.Option => "option",
            _ => "fills in",
        };

    private uint KindColour(SuggestKind k) =>
        k switch
        {
            SuggestKind.Phrase => plugin.Theme.Colour(Convs.Alerts),
            SuggestKind.Emote => plugin.Theme.Colour(Convs.Near, Dalamud.Game.Text.XivChatType.StandardEmote),
            SuggestKind.Player => plugin.Theme.Colour("tell:"),
            SuggestKind.Command or SuggestKind.Shortcut or SuggestKind.Option => plugin.Theme.Link,
            SuggestKind.World => plugin.Theme.Colour(Convs.Party),
            SuggestKind.Place => plugin.Theme.Colour(Convs.Company),
            _ => plugin.Theme.Accent,
        };
}
