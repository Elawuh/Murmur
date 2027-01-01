using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using Murmur.Core;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.UI;

// Written is for text that is drawn somewhere else, in a browser: nothing is measured then.
public sealed partial class StreamView(Plugin plugin, string id, bool written = false)
{
    private const int PageSize = 300;
    private const double FadeTime = 0.2;

    private readonly List<Block> blocks = [];
    private (string Conv, int Epoch, int Stamp, bool Mixed, int Page, ChatMessage? New, int Older, int Letters) key;
    private int version = -1;
    private ChatMessage? last;
    private int page = 1;
    private float measuredWidth,
        measuredFont;
    private bool dirty;
    private bool toBottom = true;
    private float keepFromBottom = -1;
    private float timeSpace;
    private float glide,
        lastEnd;
    private int lastFrame;
    private readonly List<(Block In, Line What)> arrived = [];
    public ChatMessage? NewFrom;
    private int left;

    // The first one that came while the player was in another program, each time they are.
    public bool Missed(ChatMessage m)
    {
        if (!plugin.Absence.Away || m.Mine || m.Quiet || left == plugin.Absence.Times)
            return false;
        left = plugin.Absence.Times;
        return true;
    }

    private readonly HashSet<ChatMessage> opened = [];
    private int behind,
        skipped;
    private bool atEnd = true,
        onButton;
    private bool tidy = true;
    private float scrolled,
        most,
        seen;
    private float pull = -1,
        hold;
    private bool fresh;
    private bool lookup;
    private HashSet<ChatMessage>? chosen;
    private bool toPin;
    private Line? lastPick;
    private bool cover;
    private string said = "";
    private float overButton;
    private DateTime saidUntil;

    public int Behind => behind;

    private static float BarRoom => UI.Draw.Px(14);

    private static float NewLine => UI.Draw.Px(18);

    // With the time in front, the eye and the star still need a little.
    private float TimeSpace => TimeInFront ? UI.Draw.Px(18) : MathF.Ceiling(UI.Draw.Size("00:00", true).X) + UI.Draw.Px(6);

    public bool Choosing => chosen is not null;

    public int Chosen => chosen?.Count ?? 0;

    public void ScrollToEnd() => toBottom = true;

    // How much there is that doesn't fit.
    public float Beyond => most;

    public void Draw(Vector2 size, string conv, IReadOnlyList<ChatMessage> messages, int newVersion, bool mixed, string empty)
    {
        using var _ = plugin.Cost.Of(Part.Messages);
        if (conv != key.Conv)
            StopChoosing();
        var at = ImGui.GetCursorPos();
        var bar = chosen is null ? 0 : UI.Draw.Px(30);
        List(size - new Vector2(0, bar), conv, messages, newVersion, mixed, empty);
        if (bar > 0)
            ChooseBar(at + new Vector2(0, size.Y - bar), new Vector2(size.X, bar), messages, mixed);
        if (said.Length > 0)
            Say(at, size - new Vector2(0, bar));
        AskLink();
    }

    private void List(Vector2 size, string conv, IReadOnlyList<ChatMessage> messages, int newVersion, bool mixed, string empty)
    {
        Turn(conv, messages, newVersion, mixed);
        var corner = ImGui.GetCursorPos();
        ScrollBar(size);
        ImGui.SetCursorPos(corner);
        using var child = Dalamud.Interface.Utility.Raii.ImRaii.Child(
            id,
            size - new Vector2(BarRoom, 0),
            false,
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar
        );
        if (!child)
            return;
        (scrolled, most, seen) = (ImGui.GetScrollY(), ImGui.GetScrollMaxY(), ImGui.GetWindowHeight());
        StartSelecting();
        var rows = InRows;
        var pad = UI.Draw.Px(8);
        var width = ImGui.GetWindowWidth() - pad - UI.Draw.Px(2);
        var inner = new Vector2(UI.Draw.Px(9), UI.Draw.Px(3));
        timeSpace = TimeSpace;
        StartDrawing();
        Measure(width - timeSpace, inner);

        if (blocks.Count == 0 && waiting is null)
        {
            (atEnd, behind, pull) = (true, 0, -1);
            UI.Draw.Text(ImGui.GetCursorScreenPos() + new Vector2(pad, UI.Draw.Px(4)), plugin.Theme.Dim, empty);
            if (Above.Length == 0)
                Earlier(conv, false, new Vector2(pad, UI.Draw.Px(8) + ImGui.GetTextLineHeight()));
            return;
        }

        var gap = UI.Draw.Px(rows ? 1 : 4);
        // Before everything it lies on, so that a click goes to it and not through it.
        var newest = NewestButton();
        var leftOff = LeftOffButton();
        (jumpsAt, jumpUp, jumpDown) = (ImGui.GetFrameCount(), leftOff, newest is { } n ? (n.At, n.Size) : null);
        var y = UI.Draw.Px(2);
        var before = glide;
        Glide(gap);
        if (Earlier(conv, blocks.Sum(b => b.Messages) + skipped < messages.Count, new Vector2(pad, y)))
            y += ImGui.GetTextLineHeight() + UI.Draw.Px(8);

        y = DrawBlocks(y, gap, width, inner);
        // Tells ImGui how tall everything is, drawn or not.
        var end = y + UI.Draw.Px(4);
        ImGui.SetCursorPos(new Vector2(0, end));
        ImGui.Dummy(new Vector2(1, 0));
        StopSelecting();

        KeepPlace(y, end, before);
        WatchLine();
        lastEnd = y;
        toBottom = false;
        pull = -1;
        overButton = newest?.Size.Y + UI.Draw.Px(4) ?? 0;
        if (newest is { } button)
            DrawNewest(button.At, button.Size, button.Text);
        if (leftOff is { } back)
            DrawLeftOff(back.At, back.Size);
        if (onButton && ImGui.IsMouseReleased(ImGuiMouseButton.Left))
            toBottom = true;
    }

    // Another conversation, more of it, or new messages in it.
    private void Turn(string conv, IReadOnlyList<ChatMessage> messages, int newVersion, bool mixed)
    {
        if (conv != key.Conv)
        {
            (page, asked) = (1, false);
            plugin.Older.Opened(conv);
        }
        Seek(conv, messages);
        if (Grown != grown && conv == key.Conv && !atEnd)
            keepFromBottom = most - scrolled;
        grown = Grown;
        // What is pinned can change anywhere, not only at the end.
        var older = conv == Convs.Pinned ? newVersion : plugin.Older.Version(conv) + Grown;
        if (asked && older != key.Older)
        {
            asked = false;
            page++;
            keepFromBottom = most - scrolled;
            if (plugin.Older.Done(conv))
                Mention("That's everything Murmur has saved");
        }
        var now = (conv, plugin.Store.Epoch, plugin.StyleStamp, mixed, page, NewFrom, older, Fonts.Letters);
        if (now != key)
        {
            if (conv != key.Conv)
            {
                Deselect();
                follow = false;
                toBottom = conv != Convs.Pinned;
                behind = 0;
                opened.Clear();
                unmuted.Clear();
            }

            if (NewFrom != key.New || conv != key.Conv)
                (newSeen, newInView) = (false, 0);
            newAt = null;
            tidy = !conv.StartsWith("find:", StringComparison.Ordinal);
            lookup = conv.StartsWith("only:", StringComparison.Ordinal) || conv.StartsWith("find:log:", StringComparison.Ordinal);
            key = now;
            version = -1;
            last = null;
            blocks.Clear();
            waiting = null;
            skipped = 0;
            glide = 0;
        }

        arrived.Clear();
        var frame = ImGui.GetFrameCount();
        fresh = plugin.Config.Animate && last is not null && conv != Convs.Battle && frame - lastFrame <= 2;
        lastFrame = frame;
        if (newVersion != version)
        {
            if (last is null && messages.Count > 0)
                plugin.Cost.Note($"{Math.Min(messages.Count, PageSize * page)} messages read again");
            Sync(messages, mixed);
            version = newVersion;
        }
    }

    // New messages push the others up over a moment.
    private void Glide(float gap)
    {
        foreach (var (b, l) in arrived)
            glide += b.Lines[0] == l ? b.Size.Y - b.Lines.Skip(1).Sum(o => o.Size.Y) + gap : l.Size.Y;
        glide = Math.Min(glide, ImGui.GetWindowHeight() / 2);
        glide *= MathF.Exp(-Math.Min(ImGui.GetIO().DeltaTime, 0.1f) * 16);
        if (glide < 0.75f)
            glide = 0;
    }

    private float DrawBlocks(float y, float gap, float width, Vector2 inner)
    {
        var pad = UI.Draw.Px(8);
        var top = ImGui.GetScrollY() - UI.Draw.Px(40);
        var bottom = top + ImGui.GetWindowHeight() + UI.Draw.Px(80);
        (newAt, TopDay) = (null, null);
        for (var i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            if (b.Day)
            {
                if (y >= top && y <= bottom)
                    DrawDay(b.First.Time.Date, new Vector2(pad, y), width);
                y += NewLine;
            }

            if (b.Above is { } run)
                y = DrawMuted(run, y, gap, y >= top && y <= bottom);

            if (b.New && i > 0)
            {
                newAt = y;
                if (y >= top && y <= bottom)
                    DrawNew(new Vector2(pad, y), width);
                y += NewLine;
            }

            Reach(b, y);
            if (TopDay is null && y + b.Size.Y > ImGui.GetScrollY())
                TopDay = b.First.Time.Date;
            if (y + b.Size.Y >= top && y <= bottom)
            {
                ImGui.PushID(i);
                var rise = MathF.Round(UI.Draw.Px(8) * (1 - Shown(b.Lines[0])));
                if (ImGui.GetScrollMaxY() > 0 || y + b.Size.Y + rise + UI.Draw.Px(6) > ImGui.GetWindowHeight())
                    rise = 0;
                DrawBlock(b, new Vector2(pad, y + rise), width, inner);
                ImGui.PopID();
            }
            else if (b.Kept)
                b.Forget();

            y += b.Size.Y + gap;
        }

        return waiting is { } last ? DrawMuted(last, y, gap, y >= top && y <= bottom) : y;
    }

    private void KeepPlace(float y, float end, float before)
    {
        if (pull >= 0)
        {
            ImGui.SetScrollY(pull);
            (glide, atEnd) = (0, pull >= ImGui.GetScrollMaxY() - 2);
            if (atEnd)
                behind = 0;
            follow = false;
        }
        else if (keepFromBottom >= 0 && page == key.Page)
        {
            ImGui.SetScrollY(Math.Max(0, end - ImGui.GetWindowHeight() - keepFromBottom));
            keepFromBottom = -1;
            atEnd = false;
        }
        else if (Hold(end))
            pull = -1;
        else if (toBottom || key.Conv != Convs.Pinned && ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - 2 - MathF.Ceiling(before))
        {
            (atEnd, behind) = (true, 0);
            // ImGui only learns the new height after this frame, so add what it grew by.
            if (glide > 0 && !toBottom)
                ImGui.SetScrollY(Math.Max(0, ImGui.GetScrollMaxY() + (y - lastEnd) - glide));
            else
            {
                ImGui.SetScrollHereY(1);
                glide = 0;
            }
        }
        else
            (glide, atEnd) = (0, false);
    }

    // Our own, next to the messages. ImGui's sits on the very edge of the window, where the handle for resizing
    // takes most of it, and gets too small to grab in a long chat.
    private void ScrollBar(Vector2 size)
    {
        if (most <= 0 || size.Y < UI.Draw.Px(40))
            return;
        ImGui.SetCursorPos(ImGui.GetCursorPos() + new Vector2(size.X - BarRoom, 0));
        var at = ImGui.GetCursorScreenPos() + new Vector2(0, UI.Draw.Px(3));
        var tall = size.Y - UI.Draw.Px(6);
        ImGui.InvisibleButton("scroll" + id, new Vector2(BarRoom, size.Y));
        var (hover, held) = (ImGui.IsItemHovered(), ImGui.IsItemActive());
        var grip = Math.Clamp(tall * seen / (seen + most), Math.Min(UI.Draw.Px(30), tall / 2), tall);
        var y = Math.Clamp(scrolled / most, 0, 1) * (tall - grip);
        var mouse = ImGui.GetMousePos().Y - at.Y;
        if (ImGui.IsItemActivated())
            hold = mouse >= y && mouse <= y + grip ? mouse - y : grip / 2;
        if (held && tall > grip)
        {
            y = Math.Clamp(mouse - hold, 0, tall - grip);
            pull = y / (tall - grip) * most;
        }
        else if (hover && ImGui.GetIO().MouseWheel is not 0 and var wheel)
            pull = Math.Clamp(scrolled - (wheel * ImGui.GetTextLineHeight() * 5), 0, most);

        var wide = MathF.Round(UI.Draw.Px(hover || held ? 7 : 5));
        var from = UI.Draw.Round(at + new Vector2(((BarRoom - wide) / 2) - UI.Draw.Px(1), y));
        var t = plugin.Theme;
        ImGui
            .GetWindowDrawList()
            .AddRectFilled(
                from,
                from + new Vector2(wide, grip),
                Theme.Alpha(
                    held ? t.Accent : t.Dim,
                    (
                        held ? 0.9f
                        : hover ? 0.7f
                        : 0.4f
                    ) * ImGui.GetStyle().Alpha
                ),
                wide / 2
            );
    }

    private (Vector2 At, Vector2 Size, string Text)? NewestButton()
    {
        onButton = false;
        if ((atEnd && behind == 0) || toBottom || (behind == 0 && ImGui.GetScrollMaxY() - ImGui.GetScrollY() < ImGui.GetWindowHeight()))
            return null;
        var text =
            behind == 0 || key.Conv == Convs.Battle ? ""
            : behind > 99 ? "99+ new"
            : $"{behind} new";
        var size = new Vector2(UI.Draw.Px(text.Length > 0 ? 34 : 24) + UI.Draw.Size(text).X, UI.Draw.Px(24));
        var at = UI.Draw.Round(
            ImGui.GetWindowPos() + new Vector2((ImGui.GetWindowWidth() - size.X) / 2, ImGui.GetWindowHeight() - size.Y - UI.Draw.Px(6))
        );
        ImGui.SetCursorScreenPos(at);
        ImGui.InvisibleButton("newest", size);
        onButton = ImGui.IsItemHovered();
        return (at, size, text);
    }

    private void DrawNewest(Vector2 at, Vector2 size, string text)
    {
        Pill(at, size, text, FontAwesomeIcon.ArrowDown, onButton);
        if (onButton && text.Length == 0)
            UI.Draw.Tip("Back to the newest");
    }

    private void Pill(Vector2 at, Vector2 size, string text, FontAwesomeIcon icon, bool hover)
    {
        var t = plugin.Theme;
        ImGui.GetWindowDrawList().AddRectFilled(at, at + size, hover ? Theme.Mix(t.Accent, t.On, 0.12f) : t.Accent, size.Y / 2);
        UI.Draw.Text(new Vector2(at.X + UI.Draw.Px(10), UI.Draw.Top(at.Y + (size.Y / 2))), t.On, text);
        UI.Draw.Icon(icon, at + new Vector2(size.X - UI.Draw.Px(12), size.Y / 2), t.On, UI.Draw.Px(10));
    }

    private bool asked;
    private int grown;

    // Goes up when messages were put in front of the others.
    public int Grown { get; set; }

    // From when the first message in sight is.
    public DateTime? TopDay { get; private set; }

    // Above the first message.
    public string Above { get; set; } = "";

    // First what is loaded already, then what was saved before that.
    private bool Earlier(string conv, bool loaded, Vector2 local)
    {
        if (!loaded && Above.Length == 0 && !plugin.Older.Can(conv))
            return false;
        ImGui.SetCursorPos(local);
        if (!loaded && Above.Length > 0)
        {
            ImGui.TextDisabled(Above);
            return true;
        }

        if (!loaded && plugin.Older.Reading(conv))
            ImGui.TextDisabled("Looking for earlier messages...");
        else if (ImGui.SmallButton("Show earlier messages"))
        {
            if (loaded)
            {
                page++;
                keepFromBottom = ImGui.GetScrollMaxY() - ImGui.GetScrollY();
            }
            else
            {
                plugin.Older.Ask(conv);
                asked = true;
            }
        }

        return true;
    }

    private void DrawDay(DateTime day, Vector2 local, float width)
    {
        ImGui.SetCursorPos(local);
        var at = ImGui.GetCursorScreenPos();
        var text = Store.Period.LongDay(day, DateTime.Today);
        if (UI.Draw.Size(text, true).X > width * 0.7f)
            text = LogWindow.DayName(day, DateTime.Today);
        var (colour, size) = (plugin.Theme.Dim, UI.Draw.Size(text, true));
        var mid = MathF.Round(at.Y + (NewLine / 2));
        var from = MathF.Round(at.X + ((width - size.X) / 2));
        var (dl, gap, line) = (ImGui.GetWindowDrawList(), UI.Draw.Px(8), Theme.Alpha(colour, 0.35f));
        dl.AddRectFilled(new Vector2(at.X, mid), new Vector2(from - gap, mid + 1), line);
        dl.AddRectFilled(new Vector2(from + size.X + gap, mid), new Vector2(at.X + width, mid + 1), line);
        UI.Draw.Text(new Vector2(from, UI.Draw.Top(mid + 0.5f, true)), colour, text, true);
    }

    private void DrawNew(Vector2 local, float width)
    {
        ImGui.SetCursorPos(local);
        var at = ImGui.GetCursorScreenPos();
        var c = plugin.Theme.Accent;
        var word = UI.Draw.Size("New", true);
        var mid = MathF.Round(at.Y + (NewLine / 2));
        ImGui
            .GetWindowDrawList()
            .AddRectFilled(new Vector2(at.X, mid), new Vector2(at.X + width - word.X - UI.Draw.Px(6), mid + 1), Theme.Alpha(c, 0.6f));
        UI.Draw.Text(new Vector2(at.X + width - word.X, mid - (word.Y / 2)), c, "New", true);
    }

    private static string Shown(string target) =>
        Names.Mask.On && EmoteGroup.IsPlayer(target) ? Names.Mask.Name(target.Split('@')[0]) : target;

    private static float Shown(Line l)
    {
        if (l.Born == 0)
            return 1;
        var x = (float)Math.Clamp((ImGui.GetTime() - l.Born) / FadeTime, 0, 1);
        if (x >= 1)
            l.Born = 0;
        return x * x * (3 - (2 * x));
    }

    private void DrawBlock(Block b, Vector2 local, float width, Vector2 inner, bool picture = false)
    {
        var t = plugin.Theme;
        var dl = UI.Draw.List;
        var pad = b.Flat ? new Vector2(UI.Draw.Px(2), 0) : inner;
        pad.Y = OneLine(b, pad.Y).Top;
        local = UI.Draw.Round(local);
        if (b.Right)
            local.X += width - b.Size.X;
        var seen = Shown(b.Lines[0]);
        // For a picture this is a place in that, not in the window.
        if (!picture)
            ImGui.SetCursorPos(local);
        var at = picture ? local : ImGui.GetCursorScreenPos();

        if (!b.Flat)
        {
            dl.AddRectFilled(at, at + b.Size, Theme.Alpha(b.Back, picture ? seen : seen * plugin.Config.BlockOpacity), UI.Draw.Px(9));
            if (b.Tag.Length > 0)
                DrawTag(b, at + pad, seen);
        }
        plugin.EmojiArt.OnColour = b.Ink;

        var looking =
            !picture
            && plugin.Config is { EyeIcon: true, Watchers: true }
            && b.First.HasSender
            && !b.First.Mine
            && plugin.Watchers.IsLooking(b.First.Name, b.First.World);
        var reply = picture ? null : OtherChannel(b, at, width);
        var corner = Corner(b, looking);
        var replyHover = reply is not null && ReplyButton(reply, local + corner);
        var go = !picture && OverMention(b, at, width);
        var goHover = go && GoButton(b.First, local + corner);

        if (b.Lines.Exists(l => l.Message.Mention))
            dl.AddRectFilled(
                at + new Vector2(b.Flat ? -UI.Draw.Px(4) : 0, UI.Draw.Px(4)),
                at + new Vector2(b.Flat ? -UI.Draw.Px(1) : UI.Draw.Px(3), b.Size.Y - UI.Draw.Px(4)),
                Theme.Alpha(t.Accent, seen),
                2
            );

        var wrap = width - timeSpace - (pad.X * 2);
        var y = pad.Y;
        // Behind all of the text, the name included.
        if (chosen is not null && !picture)
            DrawChosen(b, local.Y, width, y);

        if (b.Head is { } head)
        {
            // Big emoji make the first line taller.
            var lower = b.Below ? 0 : Rise(b.Lines[0]) - Rise(head);
            Put(head, -1, new Vector2(pad.X, y + lower), wrap, true);
            if (b.Below)
                y += head.Size.Y;
        }

        for (var i = 0; i < b.Lines.Count; i++)
        {
            var l = b.Lines[i];
            var over = l.OnRight ? Math.Max(0, MathF.Floor(b.Size.X - (pad.X * 2) - b.Indent - l.Size.X)) : 0;
            Put(l, i, new Vector2(pad.X + b.Indent + over, y), wrap - b.Indent, i == 0 && b.Head is null);
            y += l.Size.Y;
        }

        void Put(Line l, int id, Vector2 to, float room, bool named)
        {
            var paint = named && Named(l.Message, b) ? t.NamePaint(l.Message.Name, t.Accent, InkOf(b), l.Message.Job) : default;
            var before = dl.VtxBuffer.Size;
            if (picture)
            {
                ImGuiHelpers.SeStringWrapped(
                    l.Bytes,
                    Params(b, l, room) with
                    {
                        Opacity = 1,
                        TargetDrawList = dl,
                        Font = ImGui.GetFont(),
                        FontSize = ImGui.GetFontSize(),
                        ScreenOffset = at + to,
                    }
                );
                if (!paint.Plain)
                    NameArt.Shade(dl, before, paint, 1);
                plugin.EmojiArt.DrawBars();
                return;
            }

            ImGui.PushID(id);
            ImGui.SetCursorPos(local + to);
            // Letting go of the mouse at the end is no click.
            var busy = dragging && Selecting;
            var style = Params(b, l, room, Shown(l));
            if (chosen is null)
                SelectIn(b, l, at + to, style, onButton || onLeftOff || onDismiss || replyHover || goHover);
            before = dl.VtxBuffer.Size;
            var anew = DrawText(b, l, dl, style, out var r);
            if (!paint.Plain)
                NameArt.Shade(dl, before, paint, Shown(l) * ImGui.GetStyle().Alpha);
            plugin.EmojiArt.DrawBars();
            if (anew && !busy && chosen is null && !onButton && !onLeftOff && !onDismiss)
                Interact(l, r);
            ImGui.PopID();
        }

        if (b.First.Rolls is { } rolls)
            DrawRolls(rolls, at + new Vector2(pad.X + b.Indent, y + UI.Draw.Px(5)));

        if (reply is not null)
            DrawCorner(FontAwesomeIcon.Reply, t.Colour(reply), at + corner, replyHover);
        if (go)
            DrawCorner(FontAwesomeIcon.ArrowRight, t.Colour(b.First.Conv, b.First.Type), at + corner, goHover);
        if (!picture)
            Glow(b, at);
        if (looking)
            DrawEye(b, at);
        DrawBeside(b, at, local, width, y, picture, looking, reply is not null || go);
    }

    private void DrawChosen(Block b, float top, float width, float y)
    {
        var (from, low) = (0f, y + (b is { Head: { } above, Below: true } ? above.Size.Y : 0));
        for (var i = 0; i < b.Lines.Count; i++)
        {
            low = i == b.Lines.Count - 1 ? b.Size.Y : low + b.Lines[i].Size.Y;
            ImGui.PushID(i);
            ChooseLine(b.Lines[i], new Vector2(UI.Draw.Px(3), top + from), new Vector2(width + UI.Draw.Px(8), low - from));
            ImGui.PopID();
            from = low;
        }
    }

    private void DrawEye(Block b, Vector2 at)
    {
        var t = plugin.Theme;
        var mid = b.Flat ? at + new Vector2(b.Size.X + UI.Draw.Px(8), b.Size.Y / 2) : at + new Vector2(b.Size.X, UI.Draw.Px(7));
        if (!b.Flat)
            UI.Draw.List.AddCircleFilled(mid, UI.Draw.Px(7), t.Accent);
        UI.Draw.Icon(FontAwesomeIcon.Eye, mid, b.Flat ? t.Accent : t.On, UI.Draw.Px(b.Flat ? 10 : 9));
    }

    // What stands next to a block: a button, the star and the time.
    private void DrawBeside(Block b, Vector2 at, Vector2 local, float width, float y, bool picture, bool looking, bool cornerTaken)
    {
        var (t, seen) = (plugin.Theme, Shown(b.Lines[0]));
        var emoteAtMe =
            picture || chosen is not null || b.First.Type != XivChatType.StandardEmote
                ? null
                : b.Lines[0].All.LastOrDefault(m => m.EmoteAtMe > 0);
        if (!picture && chosen is null && b.Lines[^1].All.LastOrDefault(m => m.Unsent is not null) is { } failed)
        {
            var side = UI.Draw.Px(20);
            var x2 = Math.Min(b.Size.X + UI.Draw.Px(6), width - side);
            UnsentButton(failed, local + new Vector2(x2, b.Size.Y - ((UI.Draw.Px(18) + side) / 2)), side);
            return;
        }

        if (emoteAtMe is not null && plugin.EmoteBack.For(emoteAtMe) is { } emote)
        {
            var side = UI.Draw.Px(20);
            var room = b.Time.Length > 0 ? UI.Draw.Size(b.Time, true).X + UI.Draw.Px(looking ? 16 : 6) : 0;
            var beside = b.Size.X + room + UI.Draw.Px(6);
            var fits = beside + side <= width + UI.Draw.Px(3);
            if (!fits)
                beside = b.Size.X + UI.Draw.Px(4);
            BackButton(emoteAtMe, emote, local + new Vector2(beside, b.Size.Y - ((UI.Draw.Px(18) + side) / 2)), side);
            if (!fits)
                return;
        }

        var star = !picture && plugin.Stars.Count > 0 && b.Lines.Exists(l => l.All.Any(plugin.Stars.Has));
        if (star)
        {
            // On the corner the eye doesn't use, or behind a line without one.
            var beside = looking || cornerTaken;
            var mid = b.Flat ? at + new Vector2(b.Size.X + UI.Draw.Px(beside ? 20 : 8), b.Size.Y / 2) : at + new Vector2(0, UI.Draw.Px(7));
            if (!b.Flat)
                UI.Draw.List.AddCircleFilled(mid, UI.Draw.Px(7), t.Bg);
            UI.Draw.Icon(FontAwesomeIcon.Star, mid, Theme.Alpha(t.Accent, seen), UI.Draw.Px(9));
        }

        if (b.Time.Length == 0)
            return;
        var size = UI.Draw.Size(b.Time, true);
        var x = b.Right
            ? at.X - size.X - UI.Draw.Px(6)
            : at.X + b.Size.X + UI.Draw.Px(6 + (b.Flat && looking ? 10 : 0) + (b.Flat && cornerTaken ? 12 : 0) + (b.Flat && star ? 12 : 0));
        var last = b.Lines[^1];
        // On the same line as the last words.
        var top =
            b.First.Rolls is not null || (last.Big && plugin.Config.BigEmoji)
                ? b.Size.Y - size.Y - UI.Draw.Px(b.Flat ? 1 : 4)
                : y - Tall(last) + Rise(last) + UI.Draw.Foot() - UI.Draw.Foot(true);
        UI.Draw.Text(new Vector2(x, at.Y + top), Theme.Alpha(t.Dim, 0.85f * seen), b.Time, true);
    }

    // Where the letters of the first line start, below the edge of the block's inside.
    private float TagLine(Block b) => Rise(b is { Below: true, Head: { } head } ? head : b.Lines[0]);

    private void DrawTag(Block b, Vector2 at, float seen)
    {
        var ink = b.Right ? b.Ink : plugin.Theme.Colour(b.First.Conv, b.First.Type);
        var room = UI.Draw.Px(5);
        var size = new Vector2(UI.Draw.Size(b.Tag).X + (room * 2), UI.Draw.Fit(ImGui.GetFontSize() + UI.Draw.Px(1)));
        if (size.X > b.Size.X)
            return;
        var before = TimeBefore(b) is { Length: > 0 } time ? UI.Draw.Size(time).X : 0;
        var from = UI.Draw.Round(at + new Vector2(before + UI.Draw.Lean(b.Tag) - room, TagLine(b) - UI.Draw.Top(size.Y / 2)));
        UI.Draw.List.AddRectFilled(from, from + size, Theme.Alpha(ink, 0.18f * seen), UI.Draw.Px(5));
    }

    private void DrawRolls(int[] rolls, Vector2 at)
    {
        var dl = UI.Draw.List;
        var bar = UI.Draw.Px(34);
        var baseline = at.Y + UI.Draw.Px(46);
        var most = MathF.Sqrt(rolls.Max());
        for (var i = 0; i < rolls.Length; i++)
        {
            var h = Math.Max(UI.Draw.Px(3), MathF.Round(MathF.Sqrt(rolls[i]) / most * UI.Draw.Px(27)));
            var x = at.X + (i * UI.Draw.Px(37));
            dl.AddRectFilled(
                new Vector2(x, baseline - h),
                new Vector2(x + bar, baseline),
                i == rolls.Length - 1 ? plugin.Theme.Accent : plugin.Theme.Colour(Convs.Alerts),
                UI.Draw.Px(3)
            );
            var s = rolls[i].ToString();
            UI.Draw.Text(new Vector2(x + ((bar - UI.Draw.Size(s, true).X) / 2), baseline - h - UI.Draw.Px(16)), plugin.Theme.Ink, s, true);
        }
    }

    public static Action<LinkMacroPayloadType, uint> OpenPage = Game.GameActions.OpenPage;

    // The one whose link the mouse is on. Only that lights up: the marks that just say something aren't to look like buttons.
    private Line? pointed;

    private void Interact(Line l, SeStringDrawResult r)
    {
        var right = r.Clicked && ImGui.GetIO().MouseReleased[1];
        var (link, arg) = LinkOf(r);
        if (link is not (null or MessageText.TranslatedLink or MessageText.SilentLink))
        {
            pointed = l;
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }
        else if (pointed == l)
            pointed = null;
        if (link == MessageText.TranslatedLink)
            UI.Draw.Tip("Translated by Babel");
        else if (link == MessageText.SilentLink)
            UI.Draw.Tip("Hidden emote");
        else if (link is { } kind)
        {
            if (!OwnLink(l, kind, arg, r.Clicked, right))
                GameLink(l, r, kind, arg, right);
            return;
        }

        if (right)
            plugin.Window.OpenMessage(
                l.Emotes is null && l.Haul is null
                    ? l.Message
                    : new ChatMessage
                    {
                        Time = l.Message.Time,
                        Type = l.Message.Type,
                        Conv = l.Message.Conv,
                        Name = l.Message.Name,
                        World = l.Message.World,
                        Mine = l.Message.Mine,
                        Body = l.Message.Body,
                        Text = l.Emotes is { } many ? many.Text() : string.Join("\n", l.All.Select(m => m.Said)),
                    },
                Selecting && SelectedText() is { Length: > 0 } text ? () => Take(text) : null,
                () => Choose(l, false),
                key.Conv == Convs.Pinned ? null : () => Choose(l, true),
                [.. l.All]
            );
    }

    private static (LinkMacroPayloadType? Kind, uint Arg) LinkOf(SeStringDrawResult r)
    {
        if (r.InteractedPayloadOffset < 0)
            return default;
        foreach (var p in new ReadOnlySeStringSpan(r.InteractedPayloadEnvelope))
        {
            if (!p.TryGetExpression(out var kind, out var what) || !kind.TryGetUInt(out var n))
                break;
            what.TryGetUInt(out var arg);
            return ((LinkMacroPayloadType)n, arg);
        }

        return default;
    }

    // The ones Murmur makes itself.
    private bool OwnLink(Line l, LinkMacroPayloadType kind, uint arg, bool clicked, bool right)
    {
        switch (kind)
        {
            case MessageText.SenderLink:
                if (l.Message.Mine)
                    return true;
                plugin.HoverFocus.Over(l.Message.Name, l.Message.World);
                plugin.PersonTip.Show(l.Message.Name, l.Message.World);
                if (right)
                    plugin.Window.OpenGameMenu(l.Message.Name, l.Message.World);
                else if (clicked)
                    plugin.Window.OpenPlayer(l.Message.Name, l.Message.World);
                return true;
            case MessageText.TargetLink when l.Emotes is { } g && arg < g.Targets.Count:
                var parts = g.Targets[(int)arg].Split('@');
                var from = parts.Length > 1 ? parts[1] : plugin.HomeWorld;
                plugin.HoverFocus.Over(parts[0], from);
                plugin.PersonTip.Show(parts[0], from);
                if (right)
                    plugin.Window.OpenGameMenu(parts[0], from);
                else if (clicked)
                    plugin.Window.OpenPlayer(parts[0], from);
                return true;
            case MessageText.OthersLink when l.Emotes is { } g:
                var hidden = g.Targets.Skip(g.Shown(false)).ToList();
                UI.Draw.Tip(
                    string.Join("\n", hidden.Take(20).Select(Shown)) + (hidden.Count > 20 ? $"\nand {hidden.Count - 20} more" : "")
                );
                if (!clicked || right)
                    return true;
                opened.Add(l.Message);
                Recompose(l);
                return true;
            case MessageText.HaulLink:
                if (!clicked || right)
                    return true;
                if (!opened.Remove(l.Message))
                    opened.Add(l.Message);
                Recompose(l);
                return true;
            case MessageText.ChannelLink:
                if (clicked && Convs.ReplyTarget(l.Message.Conv, l.Message.Type) is { } target)
                    plugin.Window.Focus(target, "");
                return true;
            case MessageText.UrlLink when arg < l.Urls.Count:
                UI.Draw.Tip(l.Urls[(int)arg]);
                if (right)
                    UI.Draw.Copy(l.Urls[(int)arg]);
                else if (clicked)
                    OpenLink(l.Urls[(int)arg]);
                return true;
            case MessageText.PlaceLink when arg < l.Places.Count:
                var place = l.Places[(int)arg];
                UI.Draw.Tip(
                    place.IsMap ? $"Open the map: {Game.Travel.Zone(l.Message.Text).Name} ({place.Label})" : Game.Travel.Full(place)
                );
                if (right)
                    UI.Draw.Copy(Game.Travel.Full(place));
                else if (clicked && place.IsMap)
                    Game.Travel.OpenMap(place, l.Message.Text);
                else if (clicked)
                    plugin.Window.OpenPlace(place);
                return true;
        }

        return false;
    }

    private void GameLink(Line l, SeStringDrawResult r, LinkMacroPayloadType kind, uint arg, bool right)
    {
        switch (kind)
        {
            case LinkMacroPayloadType.Achievement or LinkMacroPayloadType.HowTo or LinkMacroPayloadType.PartyFinderNotification:
                if (r.Clicked && !right)
                    OpenPage(kind, arg);
                return;
            case LinkMacroPayloadType.Status:
                if (Game.GameActions.StatusOf(arg) is { } status)
                    UI.Draw.Tip(status);
                return;
        }

        switch (r.InteractedPayload)
        {
            case ItemPayload item:
                if (ImGui.IsWindowHovered())
                    plugin.Window.ItemTip(item);
                if (r.Clicked)
                    plugin.Window.OpenItem(item);
                break;
            case PlayerPayload player:
                var home = player.World.ValueNullable?.Name.ExtractText() ?? "";
                if (right)
                    plugin.Window.OpenGameMenu(player.PlayerName, home);
                else if (r.Clicked)
                    plugin.Window.OpenPlayer(player.PlayerName, home);
                break;
            case var payload:
                if (r.Clicked && !right)
                    Game.GameActions.Open(payload, l.Bytes.AsSpan(r.InteractedPayloadOffset));
                break;
        }
    }

    private void UnsentButton(ChatMessage m, Vector2 local, float side)
    {
        var (to, text) = m.Unsent!.Value;
        ImGui.SetCursorPos(local);
        if (
            UI.Draw.IconButton(
                "unsent",
                FontAwesomeIcon.Undo,
                "Put it back in the text box: " + (text.Length > 60 ? text[..60] + "..." : text),
                side,
                UI.Draw.Px(11),
                plugin.Theme.Ink,
                plugin.Theme.Raise
            )
        )
        {
            m.Unsent = null;
            var box = Box?.Takes(to) == true ? Box : plugin.Window.Input;
            if (box == plugin.Window.Input)
                plugin.Window.Focus(null, "");
            box.PutBack(to, text);
        }
    }

    private void BackButton(ChatMessage m, Game.EmoteInfo e, Vector2 local, float side)
    {
        var t = plugin.Theme;
        ImGui.SetCursorPos(local);
        var at = ImGui.GetCursorScreenPos();
        var hit = ImGui.InvisibleButton("back", new Vector2(side));
        var hover = ImGui.IsItemHovered();
        ImGui
            .GetWindowDrawList()
            .AddRectFilled(at, at + new Vector2(side), hover ? Theme.Mix(t.Raise, t.Accent, 0.45f) : t.Raise, side * 0.3f);
        if (Svc.Textures.GetFromGameIcon(new Dalamud.Interface.Textures.GameIconLookup(e.Icon)).GetWrapOrDefault() is { } tex)
            ImGui
                .GetWindowDrawList()
                .AddImageRounded(
                    tex.Handle,
                    at + Vector2.One,
                    at + new Vector2(side - 1),
                    Vector2.Zero,
                    Vector2.One,
                    0xFFFFFFFF,
                    side * 0.25f
                );
        else
            UI.Draw.Icon(FontAwesomeIcon.Reply, at + new Vector2(side / 2), t.Ink, UI.Draw.Px(11));
        if (hover)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            UI.Draw.Tip($"{e.Name} back at {Names.Short(m.Name, m.World)}");
        }
        if (hit)
            plugin.EmoteBack.Do(m, e);
    }

    public void Mention(string line) => (said, saidUntil) = (line, DateTime.UtcNow.AddSeconds(4));

    private sealed class Line
    {
        public required ChatMessage Message;
        public required byte[] Bytes
        {
            get;
            set =>
                (field, Pictures, Icons, Kept, written, OnRight, Letters) = (
                    value,
                    EmojiRenderer.Any(value),
                    value.AsSpan().IndexOf(IconStart) >= 0,
                    null,
                    null,
                    false,
                    null
                );
        }

        // Before its lines were turned around, for when they have to be made again.
        private byte[]? written;

        // Hebrew or Arabic, which is lined up on the other side.
        public bool OnRight { get; private set; }

        public bool Turned => written is not null;

        public Letters? Letters;

        public void Lay(SeStringDrawParams p)
        {
            var was = written ?? Bytes;
            if (written is null && !RightToLeft.Any(was))
                return;
            Bytes = UI.Draw.RightToLeft(was, p);
            (written, OnRight) = (was, RightToLeft.IsOnRight(was));
        }

        // Its lines are made already, so a few pixels too many must not break them once more.
        public float Room(float wrap) => written is null ? wrap : wrap + ImGui.GetFontSize();

        // Without any, the drawer need not ask about every letter.
        public bool Pictures { get; private set; }

        // The start of an icon of the game inside the text.
        private static ReadOnlySpan<byte> IconStart => [0x02, 0x12];

        public bool Icons { get; private set; }

        public Drawn? Kept;
        public int KeptAt,
            TouchedAt;

        public required List<string> Urls;
        public required List<Place> Places;
        public int Count = 1;
        public bool Big;
        public EmoteGroup? Emotes;
        public Haul? Haul;
        public List<ChatMessage>? More;
        public Vector2 Size;
        public double Born;

        public IEnumerable<ChatMessage> All => More is null ? [Message] : More.Prepend(Message);
    }

    private sealed class Block
    {
        public required ChatMessage First;
        public required bool Flat;
        public required bool Right;
        public required string Time;
        public required string Tag;
        public bool Kept;

        public void Forget()
        {
            Kept = false;
            foreach (var l in Lines)
                l.Kept = null;
            Head?.Kept = null;
        }

        public uint Back,
            Ink;
        public readonly List<Line> Lines = [];

        // Only for a table, or when the text is lined up: the name by itself, how far in the text starts, and whether that is on the next line.
        public Line? Head;
        public float Indent;
        public bool Below,
            Table;
        public Vector2 Size;
        public bool New,
            Day;

        // What is said above it about muted messages, and the opened ones it is part of.
        public Run? Above,
            Of;
        public int Messages;
    }
}
