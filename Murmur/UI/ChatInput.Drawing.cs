using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.UI;

public sealed partial class ChatInput
{
    public (int Left, int Of) Room(List<string> parts)
    {
        var command = Outbox();
        var of = command ? Splitter.Limit : plugin.Outbox.Budget(Target) - (partsSent + parts.Count > 1 ? Splitter.SuffixRoom : 0);
        return (of - (parts.Count == 0 ? 0 : plugin.Phrases.Measure(command ? Emoji.ToShortcodes(parts[^1]) : parts[^1])), of);
    }

    public static string RoomTip(int left) => left < 0 ? $"{-left} too many" : $"{left} characters left";

    public void RoomBar(Vector2 at, float width, (int Left, int Of) room, float alpha)
    {
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var tall = Math.Max(2, UI.Draw.Px(2));
        dl.AddRectFilled(at, at + new Vector2(width, tall), Theme.Alpha(t.Ink, 0.1f * alpha), tall / 2);
        var full = Math.Clamp(1 - ((float)room.Left / room.Of), 0, 1);
        if (full > 0)
            dl.AddRectFilled(
                at,
                at + new Vector2(Math.Max(tall, width * full), tall),
                Theme.Alpha(room.Left <= 50 ? t.Accent : t.Dim, alpha),
                tall / 2
            );
    }

    private void Layout(float width)
    {
        if (Big)
        {
            (tall, lines) = (false, 1);
            return;
        }
        var beside = shortWidth > 0 ? shortWidth : width * 0.5f;
        tall = text.Contains(SoftWrap.Break) || ImGui.CalcTextSize(text).X > beside - UI.Draw.Px(2);
        var room = width - UI.Draw.Px(28);
        wrapWidth = tall ? room - UI.Draw.Px(2) : float.MaxValue;
        if (wrappedAt != wrapWidth && wrappedAt != wrapWidth - ImGui.GetStyle().ScrollbarSize)
            Rewrap();
        var count = shown.Count(c => c == '\n') + 1;
        var most = Math.Clamp((int)(ImGui.GetWindowHeight() * 0.4f / ImGui.GetTextLineHeight()), 2, 8);
        if (count > most || (wrappedAt != wrapWidth && count == most))
        {
            wrapWidth -= ImGui.GetStyle().ScrollbarSize;
            if (wrappedAt != wrapWidth)
                Rewrap();
            count = shown.Count(c => c == '\n') + 1;
        }
        else if (wrappedAt != wrapWidth)
            Rewrap();

        lines = Math.Min(count, most);
        overflow = shown.Split('\n').Any(l => ImGui.CalcTextSize(l).X > (tall ? wrapWidth + UI.Draw.Px(2) : beside));
    }

    public float Height(float width)
    {
        Layout(width);
        var h = BarHeight + UI.Draw.Px(6) + (tall ? TextHeight + UI.Draw.Px(8) : 0);
        if (Big)
            return h + (Notice.Length > 0 ? RowHeight : 0);
        if (list.Items.Count > 0 && active)
            h += (Math.Min(Rows, list.Items.Count) * RowHeight) + UI.Draw.Px(10);
        else if (Preview() is { } sketched)
            h += PreviewHeight(sketched, width - UI.Draw.Px(12)) + UI.Draw.Px(6);
        if (Notice.Length > 0)
            h += RowHeight;
        if (CatIsOut)
            h += RowHeight;
        return h + (Standing().Count > 0 ? RowHeight : 0);
    }

    // Your message as it will look, or nothing when there is no need to show it.
    public ChatMessage? Preview()
    {
        var when = plugin.Config.WritingPreview;
        var turned = Said != text;
        if ((when is PreviewWhen.Off && !turned) || text.Length == 0)
            return null;
        if (previewFor != (Said, Target, plugin.PlayerName))
        {
            previewFor = (Said, Target, plugin.PlayerName);
            fancy = Bidi.Any(Said) || plugin.Phrases.Parse(Said).Any(p => p.Item2 is not null || Emoji.Any(p.Item1));
            preview = (Outbox() && !turned) || string.IsNullOrWhiteSpace(Said) ? null : Unsent(Said);
        }

        return fancy || turned || when is PreviewWhen.Always ? preview : null;
    }

    private bool fancy;

    // The parts of a long one, with the numbers they get.
    public List<string> Numbered(List<string> parts) =>
        plugin.Config.NumberParts && !Outbox() && !Several && partsSent + parts.Count > 1
            ? parts.Select((p, i) => Splitter.Number(p, partsSent + i + 1, partsSent + parts.Count)).ToList()
            : parts;

    // A command is only what is typed, so it has no name and no channel.
    public ChatMessage Unsent(string line)
    {
        var command = Outbox();
        var sb = new Lumina.Text.SeStringBuilder();
        foreach (var (part, phrase) in plugin.Phrases.Parse(line.Trim()))
            if (phrase is null)
                sb.Append(part);
            else
                MessageText.AppendPhrase(sb, phrase.Text);
        var body = sb.ToArray();
        return new ChatMessage
        {
            Time = DateTime.Now,
            Type = Target.Chan switch
            {
                _ when command => XivChatType.Echo,
                Chan.Yell => XivChatType.Yell,
                Chan.Shout => XivChatType.Shout,
                Chan.Party => XivChatType.Party,
                Chan.Alliance => XivChatType.Alliance,
                Chan.FreeCompany => XivChatType.FreeCompany,
                Chan.Linkshell => XivChatType.Ls1,
                Chan.CrossLinkshell => XivChatType.CrossLinkShell1,
                Chan.Novice => XivChatType.NoviceNetwork,
                Chan.PvpTeam => XivChatType.PvPTeam,
                Chan.Echo => XivChatType.Echo,
                Chan.Tell => XivChatType.TellOutgoing,
                _ => XivChatType.Say,
            },
            Conv = command ? Convs.Alerts : Target.Conv,
            Name = command || Target.Chan == Chan.Echo ? "" : plugin.PlayerName,
            World = plugin.HomeWorld,
            Mine = true,
            Body = body,
            Text = MessageText.Plain(body),
        };
    }

    // A long one shows its end, or its start while you are changing something further up.
    private float PreviewHeight(ChatMessage m, float width)
    {
        var most =
            own is not null ? 2
            : tall ? 3
            : 7;
        return MathF.Ceiling(Math.Min(sketch.Sketch(m, width), (ImGui.GetTextLineHeight() * 1.18f * most) + UI.Draw.Px(6)));
    }

    private void DrawPreview(ChatMessage m, float width)
    {
        var (whole, height) = (sketch.Sketch(m, width), PreviewHeight(m, width));
        var at = ImGui.GetCursorScreenPos();
        var up = caret >= text.Length ? whole - height : 0;
        ImGui.PushClipRect(at - new Vector2(UI.Draw.Px(2)), at + new Vector2(width + UI.Draw.Px(2), height + 1), true);
        sketch.DrawSketch(at - new Vector2(0, Math.Max(0, up)), width);
        ImGui.PopClipRect();
    }

    public void Draw(float width, float alpha)
    {
        using var _ = plugin.Cost.Of(Part.TextBox);
        var t = plugin.Theme;
        var pad = UI.Draw.Px(6);
        width -= pad * 2;
        var left = ImGui.GetCursorPosX() + pad;
        ImGui.SetCursorPosX(left);

        if (Notice is { Length: > 0 } notice)
        {
            UI.Draw.Text(
                ImGui.GetCursorScreenPos() + new Vector2(UI.Draw.Px(4), 0),
                DateTime.UtcNow < errorUntil ? t.Colour(Convs.Alerts, XivChatType.ErrorMessage) : t.Accent,
                UI.Draw.Fit(notice, width)
            );
            var below = ImGui.GetCursorPosY() + RowHeight;
            if (ShowsWaiting)
            {
                if (ImGui.InvisibleButton("waiting", new Vector2(Math.Max(1, width), RowHeight)))
                    TakeAllBack(plugin.Unsent.TakeBack(this));
                else if (ImGui.IsItemHovered())
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            }
            else if (DateTime.UtcNow < thanks && DateTime.UtcNow >= errorUntil && !Asking)
                CatSettings(left + UI.Draw.Px(14) + UI.Draw.Size(notice).X);

            ImGui.SetCursorPos(new Vector2(left, below));
        }

        if (Big) { }
        else if (list.Items.Count > 0 && active)
            DrawList(width);
        else if (Preview() is { } sketched)
        {
            var below = ImGui.GetCursorPosY() + PreviewHeight(sketched, width) + UI.Draw.Px(6);
            DrawPreview(sketched, width);
            ImGui.SetCursorPos(new Vector2(left, below));
        }

        if (!Big && Standing() is { Count: > 0 } signs)
        {
            ImGui.SetCursorPosX(left);
            DrawMeant(signs, width);
            ImGui.SetCursorPos(new Vector2(left, ImGui.GetCursorPosY() + RowHeight));
        }

        ImGui.SetCursorPosX(left);
        if (CatIsOut)
        {
            if (PetIsOut)
                DrawPet(width, alpha);
            else
                DrawCat(width, alpha);
            ImGui.SetCursorPos(new Vector2(left, ImGui.GetCursorPosY() + RowHeight));
        }

        DrawBar(width, alpha);
        WaitForCat(alpha);
    }

    private void DrawMeant(List<Standin> signs, float width)
    {
        var t = plugin.Theme;
        var at = ImGui.GetCursorScreenPos() + new Vector2(UI.Draw.Px(6), 0);
        var end = at.X + width - UI.Draw.Px(12);
        foreach (var (sign, words, someone) in signs)
        {
            UI.Draw.Text(at, t.Dim, sign);
            at.X += UI.Draw.Size(sign).X + UI.Draw.Px(5);
            var shown = UI.Draw.Fit(
                words.Length == 0 ? (someone ? "nobody" : "nothing")
                    : someone ? Names.Mask.Name(words)
                    : words,
                end - at.X
            );
            UI.Draw.Text(
                at,
                words.Length == 0 ? t.Colour(Convs.Alerts, XivChatType.ErrorMessage)
                    : someone ? t.NameColour(words)
                    : t.Ink,
                shown
            );
            at.X += UI.Draw.Size(shown).X + UI.Draw.Px(12);
            if (at.X > end - UI.Draw.Px(40))
                return;
        }
    }

    private void DrawBar(float width, float alpha)
    {
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorPos();
        var at = ImGui.GetCursorScreenPos();
        var h = BarHeight;
        var in3 = UI.Draw.Px(3);
        var bh = h - (in3 * 2);
        var (top, over) = (at, tall ? TextHeight + UI.Draw.Px(8) : 0);
        dl.AddRectFilled(top, top + new Vector2(width, h + over), Theme.Alpha(t.Raise, alpha), UI.Draw.Px(9));
        at.Y += over;
        origin.Y += over;

        var lw = ChannelButton(at, origin, width, alpha);
        DrawChannels();

        var right = width - in3;
        var parts = Parts();
        var total = partsSent + parts.Count;
        var narrow = own is not null && width < UI.Draw.Px(260);
        if (parts.Count > 0)
        {
            right = SendButton(at, origin, right, alpha, total, narrow);
            right -= UI.Draw.Px(4);
        }

        if (Button("pick", FontAwesomeIcon.Smile, "Emoji, emotes, phrases and macros", UI.Draw.Px(15)))
            picker.Open();
        picker.Draw(top + new Vector2(width, -UI.Draw.Px(6)));
        if (own is null && !Big && !plugin.Config.InDutyLayout)
        {
            if (Button("big", FontAwesomeIcon.ExpandAlt, "Write in a bigger box", UI.Draw.Px(11)))
            {
                CloseList();
                active = false;
                plugin.Compose.Open();
            }
        }

        if (HasText && !Big && !narrow)
        {
            if (Button("clear", FontAwesomeIcon.Times, "Clear the text", UI.Draw.Px(12)))
                ClearText();
        }

        if (plugin.Config is { CatsFound: true, CatMode: not CatMode.Off and var cat })
        {
            if (Button("cat", FontAwesomeIcon.Cat, $"{cat} is on. Click to stop", UI.Draw.Px(14)))
            {
                (plugin.Config.CatMode, plugin.Config.CatCaught) = (CatMode.Off, true);
                plugin.Save();
            }
        }

        var left = Room(parts);
        var show = parts.Count > 0 && !Big ? plugin.Config.RoomLeft : RoomLeft.Off;
        if (show == RoomLeft.Number && (!narrow || left.Left <= 50))
            right = RoomNumber(at, right, alpha, left.Left);

        var x = in3 + lw + UI.Draw.Px(6);
        shortWidth = Math.Max(UI.Draw.Px(30), right - x - UI.Draw.Px(4));
        ImGui.SetCursorPos(origin + (tall ? new Vector2(UI.Draw.Px(8), UI.Draw.Px(6) - over) : new Vector2(x, UI.Draw.Top(h / 2))));
        if (Big)
        {
            var room = shortWidth;
            var spot = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("elsewhere", new Vector2(room, ImGui.GetTextLineHeight())))
                plugin.Compose.Open();
            UI.Draw.Text(spot, Theme.Alpha(t.Dim, alpha), UI.Draw.Fit("Writing in the bigger box", room));
        }
        else
            TextBox(new Vector2(tall ? width - UI.Draw.Px(16) : shortWidth, TextHeight));

        // Also for the moment in which sending lets go of the box, or it would blink.
        if ((active || focusNext) && plugin.Config.TypingOutline)
            UI.Draw.Outline(top, top + new Vector2(width, h + over), Theme.Alpha(t.Accent, alpha), UI.Draw.Px(9));
        if (show == RoomLeft.Bar)
            RoomBar(at + new Vector2(x, h - UI.Draw.Px(tall ? 17 : 5)), shortWidth, left, alpha);
        ImGui.SetCursorPos(origin + new Vector2(0, h));
        ImGui.Dummy(Vector2.Zero);

        bool Button(string name, FontAwesomeIcon icon, string tip, float size)
        {
            right -= bh;
            ImGui.SetCursorPos(origin + new Vector2(right, in3));
            return UI.Draw.IconButton(name, icon, tip, bh, size, t.Dim, Theme.Mix(t.Raise, t.Ink, 0.12f), alpha);
        }
    }

    private float ChannelButton(Vector2 at, Vector2 origin, float width, float alpha)
    {
        var (t, h, in3) = (plugin.Theme, BarHeight, UI.Draw.Px(3));
        var bh = h - (in3 * 2);
        var command = Outbox();
        // Little ones have no room for a whole name.
        var group = command || width < UI.Draw.Px(260) ? "" : Names.OnButton(Target);
        var label = UI.Draw.Fit(
            command ? "Command"
                : Names.Mask.On && Target.Chan == Chan.Tell ? "Tell"
                : Target.Chan == Chan.Tell ? Names.Label(Target)
                : group.Length > 0 ? group
                : Target.Label,
            Math.Clamp(width * 0.3f, UI.Draw.Px(90), UI.Draw.Px(130))
        );
        var named = own is null || command || Target.Prefix != home?.Prefix || Own().Skip(1).Any();
        var byName = group.Length > 0 && Convs.IsLinkshell(Target.Conv);
        var lw = named ? ImGui.CalcTextSize(label).X + UI.Draw.Px(16) : 0;
        if (named)
        {
            ImGui.SetCursorPos(origin + new Vector2(in3));
            if (ImGui.InvisibleButton("channel", new Vector2(lw, bh)))
                ImGui.OpenPopup("channels");
            if (ImGui.IsItemHovered())
                UI.Draw.Tip(command ? "This runs as a command" : "Sends to " + Names.Of(Target) + (byName ? $" ({Target.Label})" : ""));
            var colour = command ? t.Dim : t.Colour(Target);
            UI.Draw.List.AddRectFilled(
                at + new Vector2(in3),
                at + new Vector2(in3 + lw, in3 + bh),
                Theme.Alpha(colour, alpha),
                UI.Draw.Px(7)
            );
            UI.Draw.Centred(at + new Vector2(in3, 0), new Vector2(lw, h), Theme.Alpha(t.Bg, alpha), label);
        }

        return lw;
    }

    private float SendButton(Vector2 at, Vector2 origin, float right, float alpha, int total, bool narrow)
    {
        var (t, h, in3) = (plugin.Theme, BarHeight, UI.Draw.Px(3));
        var bh = h - (in3 * 2);
        var send = (narrow, total > 1) switch
        {
            (false, true) => $"Send {partsSent + 1}/{total}",
            (false, false) => "Send",
            (true, true) => $"{partsSent + 1}/{total}",
            _ => "",
        };
        var sw = send.Length > 0 ? ImGui.CalcTextSize(send).X + UI.Draw.Px(narrow ? 10 : 16) : bh;
        right -= sw;
        ImGui.SetCursorPos(origin + new Vector2(right, in3));
        if (ImGui.InvisibleButton("send", new Vector2(sw, bh)))
            Send();
        UI.Draw.List.AddRectFilled(
            at + new Vector2(right, in3),
            at + new Vector2(right + sw, in3 + bh),
            Theme.Alpha(ImGui.IsItemHovered() ? Theme.Mix(t.Accent, t.Ink, 0.2f) : t.Accent, alpha),
            UI.Draw.Px(7)
        );
        if (send.Length > 0)
            UI.Draw.Centred(at + new Vector2(right, 0), new Vector2(sw, h), Theme.Alpha(t.On, alpha), send);
        else
            UI.Draw.Icon(FontAwesomeIcon.PaperPlane, at + new Vector2(right + (sw / 2), h / 2), Theme.Alpha(t.On, alpha), UI.Draw.Px(11));
        return right;
    }

    private float RoomNumber(Vector2 at, float right, float alpha, int left)
    {
        var (t, h) = (plugin.Theme, BarHeight);
        var n = $"{left}";
        var ns = UI.Draw.Size(n, true);
        var nw = Math.Max(ns.X, UI.Draw.Size("000", true).X);
        right -= nw + UI.Draw.Px(4);
        UI.Draw.Text(at + new Vector2(right + nw - ns.X, (h - ns.Y) / 2), Theme.Alpha(left <= 50 ? t.Accent : t.Dim, alpha), n, true);
        if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at + new Vector2(right, 0), at + new Vector2(right + nw, h)))
            UI.Draw.Tip(RoomTip(left));
        return right;
    }

    private void DrawChannels()
    {
        using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(6)));
        using var popup = ImRaii.Popup("channels");
        if (!popup)
            return;
        var t = plugin.Theme;
        foreach (var c in own is null ? Available() : Own())
        {
            using (ImRaii.PushColor(ImGuiCol.Text, t.Colour(c)))
                if (
                    UI.Draw.Option(
                        Names.Of(c),
                        c.Prefix,
                        c.Prefix == Target.Prefix,
                        ImGuiSelectableFlags.None,
                        new Vector2(UI.Draw.Px(220), 0)
                    )
                )
                {
                    SetTarget(c);
                    Meant();
                    Focus();
                }
            var cmd = c.Chan == Chan.Tell ? "/t" : Short(c);
            ImGui.SameLine();
            ImGui.SetCursorPosX(ImGui.GetWindowWidth() - ImGui.CalcTextSize(cmd).X - UI.Draw.Px(10));
            ImGui.TextDisabled(cmd);
        }
    }

    public IEnumerable<Target> Available()
    {
        yield return Target.Say;
        yield return new Target(Chan.Yell);
        yield return new Target(Chan.Shout);
        yield return new Target(Chan.Party);
        yield return new Target(Chan.FreeCompany);
        for (var i = 1; i <= 8; i++)
            if (Game.GameActions.LinkshellName("ls" + i).Length > 0)
                yield return new Target(Chan.Linkshell, i);
        for (var i = 1; i <= 8; i++)
            if (Game.GameActions.LinkshellName("cw" + i).Length > 0)
                yield return new Target(Chan.CrossLinkshell, i);
        foreach (var tell in plugin.Store.Tells.Take(5))
            if (Convs.ReplyTarget(tell) is { } t)
                yield return t;
    }

    private static string Short(Target t) =>
        t.Chan switch
        {
            Chan.Say => "/s",
            Chan.Yell => "/y",
            Chan.Shout => "/sh",
            Chan.Party => "/p",
            Chan.FreeCompany => "/fc",
            Chan.Linkshell => "/l" + t.Index,
            Chan.CrossLinkshell => "/cwl" + t.Index,
            _ => t.Prefix.Trim(),
        };

    private void TextBox(Vector2 size)
    {
        CatchUp();
        if (focusNext)
        {
            ImGui.SetKeyboardFocusHere();
            settleCaret = true;
        }

        var before = text;
        tab = move = 0;
        Arrows();
        var otherWay = OtherWay;
        var enter = InputBox(size, otherWay);
        keepCaret = -1;
        if (text.Length == 0)
            UI.Draw.Text(
                ImGui.GetItemRectMin(),
                Theme.Alpha(plugin.Theme.Dim, ImGui.GetStyle().Alpha),
                UI.Draw.Fit(Names.Hint(Target), size.X)
            );

        var was = active;
        active = ImGui.IsItemActive();
        if (active)
            (focusNext, plugin.Typed) = (false, this);
        else
            (held, changed) = (shown, false);
        if (marks.Draw("##text", shown, caret, active, Vector2.Zero) is { } fix && marks.Apply(text, fix) is { } better)
        {
            Note();
            SetText(better, fix.Start + fix.With.Length);
            Note();
            CloseList();
            Focus();
            return;
        }

        var escape = was && !active && ImGui.IsKeyPressed(ImGuiKey.Escape);
        if (escape)
        {
            // ImGui answers Escape by putting back the text from when the box was opened. Keep what was typed.
            SetText(before, before.Length);
            if (list.Items.Count > 0)
            {
                CloseList();
                Focus();
            }
            return;
        }

        // The key press that opened the box can also arrive as a typed character.
        if (text == "//" && ((DateTime.UtcNow - slashAt).TotalMilliseconds < 200 || ImGui.GetFrameCount() - slashFrame < 6))
            SetText("/", 1);
        if (text != before)
        {
            historyAt = -1;
            pet.SeesTyping();
            typedIn = true;
            if (text.Length == 0)
                partsSent = 0;
            if (SwitchChannel())
                return;
        }

        if (active)
            plugin.Panels.TypedIn = own;
        if (!was && active && Target.Chan == Chan.Tell)
            plugin.Online.Look(Target.Name, Target.World);
        if (!enter && active && Correct(before, text, caret) is { } right)
        {
            Note();
            SetText(right.Text, right.Caret);
            Note();
            CloseList();
            return;
        }

        // ImGui repeats a key that is held, which would send a long message all at once.
        var repeated = enter && !ImGui.IsKeyPressed(ImGuiKey.Enter, false) && !ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false);
        if (repeated && !NextIsDue)
        {
            Focus();
            return;
        }

        if (enter)
        {
            enterFrame = ImGui.GetFrameCount();
            Entered(otherWay);
            return;
        }

        if (!active)
        {
            // Clicking a suggestion lets go of the box for a moment.
            if (was && !focusNext)
                CloseList();
            return;
        }
        if (Undo())
            return;
        plugin.NeedLetters(text);
        Suggest();
        Note();
    }

    private bool InputBox(Vector2 size, bool otherWay)
    {
        using var colour = ImRaii.PushColor(ImGuiCol.FrameBg, 0u).Push(ImGuiCol.FrameBgHovered, 0u).Push(ImGuiCol.FrameBgActive, 0u);
        using var pad = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero);
        return ImGui.InputTextMultiline(
            "##text",
            buffer.AsSpan(),
            size,
            ImGuiInputTextFlags.EnterReturnsTrue
                // Without this, it is Ctrl+Enter that sends.
                | (otherWay && ImGui.GetIO().KeyCtrl ? ImGuiInputTextFlags.None : ImGuiInputTextFlags.CtrlEnterForNewLine)
                | ImGuiInputTextFlags.NoUndoRedo
                | ImGuiInputTextFlags.CallbackCompletion
                | ImGuiInputTextFlags.CallbackAlways
                | ImGuiInputTextFlags.CallbackCharFilter
                | (overflow ? ImGuiInputTextFlags.None : ImGuiInputTextFlags.NoHorizontalScroll),
            callback
        );
    }

    private void Entered(bool otherWay)
    {
        if (ImGui.GetIO().KeyShift && !otherWay)
        {
            SetText($"{text[..caret]}{SoftWrap.Break} {text[caret..]}", caret + 2);
            Focus();
        }
        else if (list.Items.Count > 0 && selected >= 0)
        {
            Accept(selected);
            Focus();
        }
        else if (text.Trim().Length == 0)
            CloseList();
        else
            Send(otherWay);
    }
}
