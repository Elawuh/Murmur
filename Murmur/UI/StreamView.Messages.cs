using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;
using Lumina.Text;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.UI;

public sealed partial class StreamView
{
    private void Sync(IReadOnlyList<ChatMessage> messages, bool mixed)
    {
        var from = messages.Count - (PageSize * page);
        if (last is not null)
        {
            var at = messages.Count - 1;
            while (at >= 0 && !ReferenceEquals(messages[at], last))
                at--;
            if (at >= 0)
                from = at + 1;
            else
            {
                blocks.Clear();
                waiting = null;
                skipped = 0;
                fresh = false;
            }
            if (at >= 0 && (!atEnd || Holding))
                for (var i = from; i < messages.Count; i++)
                    if (messages[i] is { Mine: false, Translation: null } && !Hidden(messages[i]))
                        behind++;
        }

        for (var i = Math.Max(0, from); i < messages.Count; i++)
            AddSafely(messages[i], mixed);
        last = messages.Count > 0 ? messages[^1] : null;

        var held = blocks.Sum(b => b.Messages);
        while (blocks.Count > 1 && (held > messages.Count || held > (PageSize * page) + 500))
        {
            held -= blocks[0].Messages;
            blocks.RemoveAt(0);
        }

        dirty = true;
    }

    private bool Hidden(ChatMessage m) => (plugin.HidesTells && Convs.IsTell(m.Conv)) || (!lookup && plugin.IsMuted(m));

    // One broken message must not stop the rest from showing, now and in every frame after this.
    private void AddSafely(ChatMessage m, bool mixed)
    {
        try
        {
            Add(m, mixed);
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "A message can't be shown");
            blocks.RemoveAll(b => b.Lines.Count == 0);
        }
    }

    private void Add(ChatMessage m, bool mixed)
    {
        var (hidden, run) = Muted(m);
        // A translation of something that was opened goes with it.
        if (hidden && !(m.Translation is not null && unmuted.Count > 0 && PutUnder(m)))
            skipped++;
        if (hidden)
            return;
        if (m.Translation is not null && PutUnder(m))
            return;
        var c = plugin.Config;
        var first = ReferenceEquals(m, NewFrom);
        var rows = InRows;
        if (c.CollapseRepeats && m.Type == XivChatType.StandardEmote && !first && run is null && Fold(m))
            return;
        if (c.TidyLog && tidy && !first && waiting is null && run is null && Gather(m))
            return;
        var prev = blocks.Count > 0 ? blocks[^1] : null;
        if (
            prev is not null
            && !first
            && prev.Of == run
            && c.CollapseRepeats
            && prev.Lines[^1] is { Haul: null }
            && prev.Lines[^1] is { } l
            && l.Message.Text == m.Text
            && l.Message.Name == m.Name
            && l.Message.Type == m.Type
            && l.Message.Silent == m.Silent
            && l.Message.Time.Date == m.Time.Date
            && m.Rolls is null
            && !IsRule(m)
        )
        {
            l.Count++;
            (l.More ??= []).Add(m);
            prev.Messages++;
            l.Bytes = Compose(m, prev, prev.Lines.Count == 1, l.Urls, l.Places, l.Count);
            l.Size = default;
            return;
        }

        var join =
            prev is not null
            && !first
            && waiting is null
            && prev.Of == run
            && !rows
            && m.HasSender
            && prev.First.HasSender
            && prev.First.Name == m.Name
            && prev.First.World == m.World
            && prev.First.Conv == m.Conv
            && prev.First.Type == m.Type
            && prev.First.Mine == m.Mine
            && m.Time - prev.Lines[^1].Message.Time < TimeSpan.FromMinutes(5);
        if (!join)
        {
            var time = ClockOf(m);
            var shown = blocks.FindLast(b => b.Time.Length > 0)?.Time;
            var day =
                m.IsNote ? false
                : prev is null or { First.IsNote: true } ? m.Time.Date != DateTime.Today
                : m.Time.Date > prev.Lines[^1].Message.Time.Date;
            blocks.Add(
                prev = new Block
                {
                    First = m,
                    Flat = rows || !(m.HasSender || m.IsNote),
                    Right = m.Mine && !rows && m.HasSender,
                    Time = TimeInFront || m.IsNote || (time == shown && !day) ? "" : time,
                    // A pinned macro says where it is from by itself.
                    Tag = TagOf(m, mixed && !(key.Conv == Convs.Pinned && Convs.IsEvents(m.Conv))),
                    New = first,
                    Day = day,
                    Above = waiting ?? (prev?.Of == run ? null : run),
                    Of = run,
                }
            );
            waiting = null;
            prev.Back = prev.Right ? plugin.Theme.Mine(m.Conv, m.Type) : plugin.Theme.Bubble(m.Conv);
            if (sketched is not null)
                prev.Back = Theme.Mix(plugin.Theme.Bg | 0xFF000000, prev.Back, 0.22f);
            prev.Ink = prev.Right ? Theme.InkOn(prev.Back) : 0;
            // The name would push the first row of a table out of line with the others.
            prev.Table = !c.LineUp && Columns.IsRow(m.Text);
            if ((c.LineUp || prev.Table) && !prev.Flat && !prev.Right)
                prev.Head = HeadOf(m, prev);
        }

        var urls = new List<string>();
        var places = new List<Place>();
        var line = new Line
        {
            Message = m,
            Urls = urls,
            Places = places,
            Bytes = Compose(m, prev!, !join, urls, places, 1),
            Born = fresh ? ImGui.GetTime() : 0,
            Big = m.HasSender && Emoji.Only(m.Text) is > 0 and <= 8,
        };
        prev!.Lines.Add(line);
        if (fresh)
            arrived.Add((prev, line));
        prev.Messages++;
        prev.Size = default;
    }

    // A translation goes into the block of what was said, below that.
    private bool PutUnder(ChatMessage m)
    {
        for (var i = blocks.Count - 1; i >= 0; i--)
        {
            var b = blocks[i];
            var at = b.Lines.FindLastIndex(l => l.All.Any(o => m.Of is { } of ? o == of : m.Translation!.IsOf(o)));
            if (at < 0)
                continue;
            while (at + 1 < b.Lines.Count && b.Lines[at + 1].Message.Translation is not null)
                at++;
            var line = new Line
            {
                Message = m,
                Urls = [],
                Places = [],
                Bytes = [],
                Born = fresh ? ImGui.GetTime() : 0,
            };
            line.Bytes = ComposeUnder(m, b, line.Urls);
            b.Lines.Insert(at + 1, line);
            if (fresh)
                arrived.Add((b, line));
            b.Messages++;
            b.Size = default;
            return true;
        }

        return false;
    }

    private byte[] ComposeUnder(ChatMessage m, Block b, List<string> urls)
    {
        var sb = new SeStringBuilder();
        urls.Clear();
        AppendTranslation(sb, m, b, urls);
        return sb.ToArray();
    }

    // Softer than what was said.
    private void AppendTranslation(SeStringBuilder sb, ChatMessage m, Block b, List<string> urls)
    {
        var t = plugin.Theme;
        var ink = b.Ink != 0 ? Theme.Mix(b.Ink, b.Back, 0.25f) : t.Dim;
        var body = System.Text.Encoding.UTF8.GetBytes(m.Said);
        if (Names.Mask.On)
            body = MessageText.Hide(body, Names.Mask, KindOf(m));
        sb.PushColorRgba(ink).PushLink(MessageText.TranslatedLink, 0, 0, 0).Append(EmojiRenderer.TranslatedMark).PopLink().Append(" ");
        if (RightToLeft.Any(body))
            sb.Append(RightToLeft.Start.ToString());
        MessageText.AppendBody(sb, body, [], new MessageText.Style(ink, b.Ink != 0 ? b.Ink : t.Link, null, null), urls);
        sb.PopColor();
    }

    // Macros and plugins draw lines between things. Two of those are the end of one thing and the start of the next.
    private static bool IsRule(ChatMessage m) => m.Type == XivChatType.Echo && !m.Text.Any(char.IsLetterOrDigit);

    // What is pinned keeps it beside, as a macro may have columns.
    private bool TimeInFront => !written && plugin.Config.TimeInFront && key.Conv != Convs.Pinned;

    private string ClockOf(ChatMessage m) => m.Time.ToString(plugin.Config.Clock24 ? "HH:mm" : "h:mm");

    private string TimeBefore(ChatMessage m) => TimeInFront ? $"[{ClockOf(m)}] " : "";

    // In front of a whole block. The back of the channel needs some room.
    private string TimeBefore(Block b) =>
        TimeBefore(b.First) is { Length: > 0 } time ? time + (b is { Flat: false, Tag.Length: > 0 } ? " " : "") : "";

    // The same for a line by where it is in its block. The first one has it before the name.
    private string TimeBefore(Block b, int line, ChatMessage m)
    {
        if (line == 0)
            return b.Head is null ? TimeBefore(m) : "";
        if (Columns.IsRow(m.Text) || m.Translation is not null)
            return "";
        // Lined up text stays lined up, unless there is a new time to tell.
        return b.Head is not null && ClockOf(b.Lines[line - 1].Message) == ClockOf(m) ? "" : TimeBefore(m);
    }

    private void AppendTime(SeStringBuilder sb, string time, Block? b = null)
    {
        if (time.Length > 0)
            sb.PushColorRgba(b is { Right: true } ? Theme.Mix(b.Ink, b.Back, 0.25f) : plugin.Theme.Dim).Append(time).PopColor();
    }

    private bool Fold(ChatMessage m)
    {
        var text = "";
        for (var i = blocks.Count - 1; i >= Math.Max(0, blocks.Count - 5); i--)
        {
            var b = blocks[i];
            var l = b.Lines[^1];
            var was = l.Message;
            if (
                was.Type != XivChatType.StandardEmote
                || m.Time - was.Time > TimeSpan.FromMinutes(5)
                || (i < blocks.Count - 1 && blocks[i + 1].New)
            )
                return false;
            if (was.Name != m.Name || was.World != m.World || was.Silent != m.Silent)
                continue;
            if (text.Length == 0)
                text = MessageText.PlainNames(m.Body);
            if (l.Emotes is null)
            {
                var first = MessageText.PlainNames(was.Body);
                if (first == text)
                    continue;
                if ((l.Emotes = EmoteGroup.Of(m.Name, first, text)) is null)
                    continue;
                for (var n = 1; n < l.Count; n++)
                    l.Emotes.Add(first);
            }
            else if (!l.Emotes.Add(text))
                continue;

            b.Messages++;
            (l.More ??= []).Add(m);
            l.Bytes = ComposeEmotes(l);
            l.Size = default;
            return true;
        }

        return false;
    }

    private static Loot? Got(ChatMessage m) =>
        m.Type is XivChatType.LootNotice or XivChatType.Progress or XivChatType.Gathering
            ? Loot.Read(m.Type, m.Text, MessageText.Item(m.Body))
            : null;

    private bool Gather(ChatMessage m)
    {
        if (blocks.Count == 0 || Got(m) is not { } got)
            return false;
        var at = blocks.Count - 1;
        if (!Together(blocks[at], m))
            return false;
        if (blocks[at].Lines[0] is { Haul: { } haul } into)
        {
            haul.Add(got);
            blocks[at].Messages++;
            into.More!.Add(m);
            Recompose(into);
            return true;
        }

        var before = blocks[at].Messages;
        if (before < 2)
        {
            if (at == 0 || blocks[at].New || blocks[at - 1].Lines[0].Haul is not null || !Together(blocks[at - 1], blocks[at].First))
                return false;
            var gone = blocks[at--];
            (blocks[at].Lines[0].More ??= []).AddRange(gone.Lines[0].All);
            blocks[at].Messages += gone.Messages;
            blocks.RemoveAt(at + 1);
            arrived.RemoveAll(a => a.In == gone);
        }

        var line = blocks[at].Lines[0];
        (line.More ??= []).Add(m);
        blocks[at].Messages++;
        line.Haul = new Haul();
        foreach (var one in line.All)
            line.Haul.Add(Got(one)!.Value);
        Recompose(line);
        return true;
    }

    private static bool Together(Block b, ChatMessage m) =>
        b.Lines.Count == 1
        && m.Time - b.Lines[0].All.Last().Time < TimeSpan.FromMinutes(2)
        && (b.Lines[0].Haul is not null || Got(b.First) is not null);

    private byte[] ComposeHaul(Line l)
    {
        var t = plugin.Theme;
        var all = opened.Contains(l.Message);
        var sb = new SeStringBuilder();
        AppendTime(sb, TimeBefore(l.Message));
        sb.PushLink(MessageText.HaulLink, 0, 0, 0)
            .Append(l.Haul!.Text())
            .PushColorRgba(t.Dim)
            .Append(all ? "  show less" : $"  show all {l.All.Count()}")
            .PopColor()
            .PopLink();
        if (!all)
            return sb.ToArray();
        l.Urls.Clear();
        l.Places.Clear();
        foreach (var m in l.All)
        {
            sb.AppendNewLine().Append("   ");
            MessageText.AppendBody(
                sb,
                Names.Mask.On ? MessageText.Hide(m.Body, Names.Mask, KindOf(m)) : m.Body,
                [],
                new MessageText.Style(t.Accent, t.Link, null, null),
                l.Urls,
                l.Places
            );
        }

        return sb.ToArray();
    }

    private void Recompose(Line l)
    {
        l.Bytes = l.Haul is not null ? ComposeHaul(l) : ComposeEmotes(l);
        l.Size = default;
        dirty = true;
    }

    private byte[] ComposeEmotes(Line l)
    {
        var (g, m, t) = (l.Emotes!, l.Message, plugin.Theme);
        var sb = new SeStringBuilder();
        var mask = Names.Mask;
        AppendTime(sb, TimeBefore(m));
        var named = !m.Mine && g.Before.StartsWith(m.Name, StringComparison.Ordinal);
        if (named)
        {
            sb.PushLink(MessageText.SenderLink, 0, 0, 0);
            WriteName(sb, m.Name, t.Colour(m.Conv, m.Type), m.Job);
            sb.PopLink();
        }

        var start = named ? g.Before[m.Name.Length..] : g.Before;
        MessageText.AppendNames(sb, (mask.On ? mask.Text(start, Mask.Kind.Emote) : start) + " ");
        var shown = g.Shown(opened.Contains(m));
        for (var i = 0; i < shown; i++)
        {
            if (i > 0)
                sb.Append(i == g.Targets.Count - 1 ? " and " : ", ");
            var link = EmoteGroup.IsPlayer(g.Targets[i]);
            if (link)
                sb.PushLink(MessageText.TargetLink, (uint)i, 0, 0);
            if (link && !mask.On && g.Targets[i].Split('@') is var parts)
            {
                var world = parts.Length > 1 ? parts[1] : "";
                WriteName(sb, parts[0], t.Colour(m.Conv, m.Type), world: world);
                if (world.Length > 0 && plugin.Nicknames.Of(parts[0], world).Length == 0)
                    MessageText.AppendNames(sb, "@" + world);
            }
            else
                MessageText.AppendNames(sb, Shown(g.Targets[i]));
            if (link)
                sb.PopLink();
        }

        if (shown < g.Targets.Count)
            sb.Append(" and ")
                .PushLink(MessageText.OthersLink, 0, 0, 0)
                .PushColorRgba(t.Link)
                .Append($"{g.Targets.Count - shown} others")
                .PopColor()
                .PopLink();
        sb.Append(g.After);
        if (g.Count > g.Targets.Count)
            sb.PushColorRgba(t.Dim).Append($"  ×{g.Count}").PopColor();
        return sb.ToArray();
    }

    // A name inside a line, in its own colour.
    private void WriteName(SeStringBuilder sb, string name, uint plain, byte job = 0, string world = "")
    {
        if (!plugin.Config.NameColours || Names.Mask.On)
        {
            sb.Append(Names.Mask.On ? Names.Mask.Name(name) : plugin.NameLengths.Of(name, world));
            return;
        }

        var paint = plugin.Theme.NamePaint(name, null, plain, job);
        sb.PushColorRgba(paint.Plain ? paint.Colour : paint.Ink);
        if (paint.Glow != 0)
            sb.PushEdgeColorRgba(paint.Edge);
        sb.Append(plugin.NameLengths.Of(name, world));
        if (paint.Glow != 0)
            sb.PopEdgeColor();
        sb.PopColor();
    }

    // The game's own emotes only have capitals in names. In someone's own words they could be anything.
    private bool IsPlayer(ChatMessage m, string name) =>
        m.Type == XivChatType.StandardEmote
        || name == m.Name
        || name == plugin.PlayerName
        || plugin.Store.People.Any(p => p.Name == name)
        || Game.GameActions.Nearby(name, "") is not null;

    private static List<Places.Found> FindPlaces(string piece, string whole) => Places.Find(piece, whole, Game.Travel.World);

    private static string TagOf(ChatMessage m, bool mixed)
    {
        var known = m.Type is XivChatType.Yell or XivChatType.Shout or XivChatType.Alliance;
        if (m.IsNote || m.IsEmote || (!known && (!mixed || m.Conv == Convs.Near)))
            return "";
        var target = Convs.ReplyTarget(m.Conv, m.Type);
        if (!Convs.IsTell(m.Conv))
            return Names.Tag(m.Conv, target?.Label ?? Names.Of(m.Conv));
        return m.Mine ? "To " + (target is null ? Names.Of(m.Conv) : Names.Short(target.Name, target.World)) : "Tell";
    }

    private Line HeadOf(ChatMessage m, Block b)
    {
        var sb = new SeStringBuilder();
        if (Names.Mask.On)
            Names.Mask.Learn(m.Name, true);
        Header(sb, m, b);
        return new Line
        {
            Message = m,
            Urls = [],
            Places = [],
            Bytes = sb.ToArray(),
            Born = fresh ? ImGui.GetTime() : 0,
        };
    }

    // Your own tells already say who they are to.
    private static bool Named(ChatMessage m, Block b) =>
        (m.HasSender && !b.Right && !(m.Mine && b.Tag.Length > 0 && Convs.IsTell(m.Conv))) || m.IsOwnEmote;

    // The channel and the name in front of a message.
    private void Header(SeStringBuilder sb, ChatMessage m, Block b)
    {
        var (t, on, mask) = (plugin.Theme, b.Ink, Names.Mask);
        AppendTime(sb, TimeBefore(b), b);
        if (b.Tag.Length > 0)
            sb.PushLink(MessageText.ChannelLink, 0, 0, 0)
                .PushColorRgba(on != 0 ? on : t.Colour(m.Conv, m.Type))
                .Append(b.Tag)
                .PopColor()
                .PopLink()
                .Append("   ");
        if (Named(m, b))
        {
            var c = plugin.Config;
            var away = m.World.Length > 0 && m.World != plugin.HomeWorld;
            var plain = InkOf(b);
            var paint = t.NamePaint(m.Name, t.Accent, plain, m.Job);
            var shown = mask.On ? mask.Name(m.Name) : plugin.NameLengths.Of(m.Name, m.World);
            sb.PushLink(MessageText.SenderLink, 0, 0, 0).PushColorRgba(c.NameColours ? t.NameColour(m.Name, plain, m.Job) : t.Accent);
            if (c.JobIcons && (c.JobIconsAll || ChatListener.IsGroup(m.Type)) && JobNames.Icon(m.Job) is > 0 and var job)
                sb.AppendIcon(job).Append(" ");
            if (paint.Plain)
                sb.Append(shown);
            else
            {
                sb.PushColorRgba(paint.Ink);
                if (paint.Glow != 0)
                    sb.PushEdgeColorRgba(paint.Edge);
                sb.Append(shown);
                if (paint.Glow != 0)
                    sb.PopEdgeColor();
                sb.PopColor();
            }

            var doing = "";
            if (!m.Mine && plugin.People.StatesOf(m.Name, m.World) is var states && (states > 0 || m.Standing > 0))
                foreach (var s in Statuses.InChat(states, m.Standing, m.Conv == Convs.Novice, c).Take(c.SeveralInChat ? int.MaxValue : 1))
                    if (s == Statuses.Away)
                        sb.Append(((char)(EmojiRenderer.FirstStatus + s)).ToString());
                    else
                        doing += (char)(EmojiRenderer.FirstStatus + s);
            if (
                c.AltNames
                && !mask.On
                && plugin.Alts.Main(m.Name) is var main
                && main != m.Name
                && plugin.Alts.Of(m.Name, m.World) is not null
            )
                sb.PushColorRgba(t.Dim).Append($" ({Names.Short(main, "")})").PopColor();
            if (away && c.WorldIcon)
                sb.Append(" " + EmojiRenderer.WorldMark);
            if (away && c.ShowWorlds && !mask.On)
                sb.Append(c.WorldIcon ? m.World : $" ({m.World})");
            var marks =
                (c.FriendIcon && plugin.People.IsFriend(m.Name, m.World) ? EmojiRenderer.FriendMark : "")
                + (
                    c.CompanyIcon && !m.Mine && m.Conv != Convs.Company && plugin.People.IsCompany(m.Name, m.World)
                        ? EmojiRenderer.CompanyMark
                        : ""
                )
                + (c.SyncIcon ? SyncMarks(plugin.People.SyncedBy(m.Name, m.World)) : "")
                + doing;
            if (marks.Length > 0)
                sb.Append(away && (c.WorldIcon || c.ShowWorlds) ? marks : " " + marks);
            sb.PopColor().PopLink();
        }
    }

    private byte[] Compose(ChatMessage m, Block b, bool first, List<string> urls, List<Place> places, int count)
    {
        try
        {
            return ComposeAll(m, b, first, urls, places, count);
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "A message can't be written with its formatting, so it is shown as plain text");
            urls.Clear();
            places.Clear();
            return Bare(m);
        }
    }

    private static byte[] Bare(ChatMessage m) => System.Text.Encoding.UTF8.GetBytes($"{Names.Mask.Name(m.Name)}  {TextOf(m)}".Trim());

    private byte[] ComposeAll(ChatMessage m, Block b, bool first, List<string> urls, List<Place> places, int count)
    {
        var t = plugin.Theme;
        var sb = new SeStringBuilder();
        var on = b.Ink;
        var mask = Names.Mask;
        if (mask.On)
        {
            mask.Learn(m.Name, true);
            foreach (var f in m.Fighters ?? [])
                if (f.Text != "You")
                    mask.Learn(f.Text, false);
        }

        if (first && b.Head is null)
        {
            Header(sb, m, b);
            if (Named(m, b))
                sb.Append(m.IsOwnEmote ? " " : "  ");
        }
        else if (!first)
            // Of a repeated one, when it was said first.
            AppendTime(sb, count > 1 ? TimeBefore(b, b.Lines.Count - 1, b.Lines[^1].Message) : TimeBefore(b, b.Lines.Count, m), b);

        urls.Clear();
        var words = m.Mine || m.Conv is Convs.Log or Convs.Battle ? [] : plugin.HighlightWords;
        var talk = m.Name.Length > 0 && !Convs.IsEvents(m.Conv);
        var rp =
            !talk || !plugin.Config.RpStyles ? null
            : b.Right ? new MessageText.RpColours(0, Theme.Mix(on, b.Back, 0.25f), Theme.Mix(on, b.Back, 0.4f))
            : new MessageText.RpColours(t.Speech, t.Action, t.Ooc);
        places.Clear();
        var body = plugin.Config.JobIcons && m.Fighters is { } people ? MessageText.AddJobs(m.Body, people) : m.Body;
        // Down to the colour of the text around it.
        var plain = t.Colour(m.Conv, m.Type);
        if (Theme.AlertStrength < 1 && (m.Conv == Convs.Alerts || m.PluginTag.Length > 0))
            body = MessageText.Recolour(body, c => Theme.Mix(plain, c, Theme.AlertStrength), id => Theme.GameColour(id, t.Light));
        if (m.Translation is { } translation)
        {
            // What it translates isn't here.
            if (mask.On)
                mask.Learn(translation.Name, true);
            WriteName(sb, translation.Name, plain);
            sb.Append("  ");
            AppendTranslation(sb, m, b, urls);
            return sb.ToArray();
        }

        if (mask.On)
            body = MessageText.Hide(body, mask, KindOf(m));
        else if (m.IsEmote && plugin.Config.NameColours)
            body = EmoteNames.Write(
                body,
                name => IsPlayer(m, name),
                (to, name) =>
                {
                    // A highlighted one is left to its highlight.
                    if (MessageText.Find(name, words).At >= 0)
                        to.Append(name);
                    else
                        WriteName(to, name, plain, name == m.Name ? m.Job : (byte)0);
                }
            );
        if (plugin.Config.PluginTags && plugin.PluginTags.Of(m) is { } from)
        {
            body = PluginTag.Remove(body);
            sb.Append(plugin.EmojiArt.MarkOf(from) + " ")
                .PushColorRgba(t.PluginColour(from.Name, plain))
                .Append(from.Name)
                .PopColor()
                .Append("  ");
        }

        if (m.Silent)
            sb.PushLink(MessageText.SilentLink, 0, 0, 0)
                .PushColorRgba(t.Dim)
                .Append(EmojiRenderer.SilentMark)
                .PopColor()
                .PopLink()
                .Append(" ");
        var aside = m.Conv == Convs.Party && m.Name.Length == 0;
        if (aside)
            sb.PushColorRgba(t.Dim);
        if (RightToLeft.Any(body))
            sb.Append(RightToLeft.Start.ToString());
        MessageText.AppendBody(
            sb,
            written ? body : Columns.Align(body),
            words,
            new MessageText.Style(
                b.Right ? on : t.Accent,
                on != 0 ? on : t.Link,
                rp,
                talk && plugin.Config.Places && !written ? FindPlaces : null
            ),
            urls,
            places
        );
        if (aside)
            sb.PopColor();
        if (count > 1)
            sb.PushColorRgba(on != 0 ? on : t.Dim).Append($"  ×{count}").PopColor();
        return sb.ToArray();
    }

    // One message by itself, for somewhere else than a window.
    // Instead of what is picked in the settings, for a page with a layout of its own.
    public bool? Rows;

    private bool InRows => Rows ?? plugin.Config.Layout == Layout.Rows;

    public Written Write(ChatMessage m)
    {
        var b = Alone(m);
        var head = new SeStringBuilder();
        Header(head, m, b);
        var urls = new List<string>();
        var body = Compose(m, b, false, urls, [], 1);
        return new Written(
            head.ToArray(),
            body,
            urls,
            TagOf(m, false),
            TagOf(m, true),
            InkOf(b),
            b.Right ? b.Ink : plugin.Theme.Colour(m.Conv, m.Type),
            b.Back,
            b.Flat,
            b.Right,
            m.HasSender && Emoji.Only(m.Text) is > 0 and <= 8
        );
    }

    // Only the translation, for the block of what it translates.
    public byte[] WriteUnder(ChatMessage m) => ComposeUnder(m, Alone(m.Of!), []);

    private Block Alone(ChatMessage m)
    {
        var rows = InRows;
        var b = new Block
        {
            First = m,
            Flat = rows || !(m.HasSender || m.IsNote),
            Right = m.Mine && !rows && m.HasSender,
            Time = "",
            Tag = "",
            New = false,
            Day = false,
        };
        b.Back = b.Right ? plugin.Theme.Mine(m.Conv, m.Type) : plugin.Theme.Bubble(m.Conv);
        b.Ink = b.Right ? Theme.InkOn(b.Back) : 0;
        return b;
    }

    // The tag says where it is from. Mixed is the one in a chat with messages from everywhere.
    public sealed record Written(
        byte[] Head,
        byte[] Body,
        List<string> Urls,
        string Tag,
        string MixedTag,
        uint Ink,
        uint TagInk,
        uint Back,
        bool Flat,
        bool Right,
        bool Big
    );

    public static Mask.Kind KindOf(ChatMessage m) =>
        m.Type is XivChatType.StandardEmote or XivChatType.FreeCompanyLoginLogout or XivChatType.PvpTeamLoginLogout ? Mask.Kind.Emote
        : m.Name.Length > 0 && !Convs.IsEvents(m.Conv) ? Mask.Kind.Talk
        : Mask.Kind.Event;

    public static string TextOf(ChatMessage m)
    {
        if (!Names.Mask.On)
            return m.Said;
        Names.Mask.Learn(m.Name, true);
        return MessageText.Plain(MessageText.Hide(m.Body, Names.Mask, KindOf(m)));
    }

    private float LineHeight(Line l) => l.Big && plugin.Config.BigEmoji ? EmojiRenderer.BigLine : 1.18f;

    private SeStringDrawParams Params(Block b, Line l, float wrap, float alpha = 1) =>
        new()
        {
            Opacity = alpha * ImGui.GetStyle().Alpha,
            WrapWidth = l.Room(wrap),
            Color = InkOf(b),
            // No outline unless the text asks for one: Dalamud can carry one over from a text of another plugin.
            EdgeColor = 0,
            LinkUnderlineThickness = 0,
            LinkHoverBackColor = l == pointed ? Theme.Alpha(b.Right ? b.Ink : plugin.Theme.Ink, 0.16f) : 0,
            LinkActiveBackColor = l == pointed ? Theme.Alpha(b.Right ? b.Ink : plugin.Theme.Ink, 0.28f) : 0,
            // The game keeps a set of text colours for dark windows and one for light. Pick by our background, not the game's.
            ThemeIndex = (b.Right ? Theme.Bright(b.Back) > 0.45f : plugin.Theme.Light) ? 1 : 0,
            GetEntity =
                !l.Pictures ? null
                : b.Right ? plugin.EmojiArt.EntitiesOn
                : plugin.EmojiArt.Entities,
            LineHeight = LineHeight(l),
        };

    private uint InkOf(Block b) =>
        b.Right ? b.Ink
        : PlainText(b.First) ? plugin.Theme.Ink
        : plugin.Theme.Colour(b.First.Conv, b.First.Type);

    private bool PlainText(ChatMessage m) =>
        m.HasSender
        && m.Type is not (XivChatType.Yell or XivChatType.Shout)
        && !(InRows ? plugin.Config.RowColours : plugin.Config.BlockColours);

    private void Measure(float width, Vector2 inner)
    {
        var font = ImGui.GetFontSize();
        var same = width == measuredWidth && font == measuredFont;
        if (same && !dirty)
            return;
        if (!same)
            plugin.Cost.Note($"{blocks.Count} blocks measured for another width");
        foreach (var b in blocks)
        {
            if (same && b.Size.Y > 0 && b.Lines.TrueForAll(l => l.Size.Y > 0))
                continue;
            var pad = b.Flat ? new Vector2(UI.Draw.Px(2), 0) : inner;
            var p = Params(b, b.Lines[0], width - (pad.X * 2)) with
            {
                TargetDrawList = default(ImDrawListPtr),
                Font = ImGui.GetFont(),
                FontSize = font,
                ScreenOffset = Vector2.Zero,
                WrapWidth = width - (pad.X * 2),
            };
            var total = Vector2.Zero;
            if (b.Head is { } head)
            {
                if (!same || head.Size.Y == 0)
                    head.Size = ImGuiHelpers
                        .SeStringWrapped(head.Bytes, p with { GetEntity = plugin.EmojiArt.Entities, LineHeight = LineHeight(head) })
                        .Size;
                // Below it when the name would leave too little room.
                b.Below = b.Table || head.Size.X > p.WrapWidth / 2;
                b.Indent = MathF.Round(
                    b.Table ? 0
                    : b.Below ? UI.Draw.Px(10)
                    : head.Size.X + UI.Draw.Px(7)
                );
                total = b.Below ? head.Size : new Vector2(head.Size.X, 0);
                p.WrapWidth -= b.Indent;
            }

            foreach (var l in b.Lines)
            {
                if (!same || l.Size.Y == 0)
                {
                    plugin.NeedLetters(l.Message.Text);
                    (p.LineHeight, p.GetEntity) = (LineHeight(l), l.Pictures ? plugin.EmojiArt.Entities : null);
                    try
                    {
                        l.Lay(p);
                        l.Size = ImGuiHelpers.SeStringWrapped(l.Bytes, p with { WrapWidth = l.Room(p.WrapWidth!.Value) }).Size;
                    }
                    catch (Exception e)
                    {
                        // One broken message must not stop the rest from showing.
                        Svc.Log.Warning(e, "A message can't be drawn with its formatting, so it is shown as plain text");
                        l.Bytes = Bare(l.Message);
                        l.Size = ImGuiHelpers.SeStringWrapped(l.Bytes, p).Size;
                    }
                }

                total = new Vector2(Math.Max(total.X, b.Indent + l.Size.X), total.Y + l.Size.Y);
            }

            if (b.First.Rolls is { } r)
                total = new Vector2(Math.Max(total.X, b.Indent + (r.Length * UI.Draw.Px(37))), total.Y + UI.Draw.Px(56));
            var one = OneLine(b, pad.Y);
            b.Size = new Vector2(total.X + (pad.X * 2), one.Tall + total.Y - Tall(one.Line));
        }

        (measuredWidth, measuredFont, dirty) = (width, font, false);
    }

    // How tall a block with a single line is, and where that line starts in it.
    private (Line Line, float Tall, float Top) OneLine(Block b, float pad)
    {
        var line = b is { Below: true, Head: { } head } ? head : b.Lines[0];
        var tall = Tall(line) + (pad * 2);
        if (b.Flat || (b.Lines[0].Big && plugin.Config.BigEmoji))
            return (line, tall, pad);
        tall = UI.Draw.Fit(tall);
        return (line, tall, Math.Max(0, UI.Draw.Top(tall / 2) - Rise(line)));
    }

    // Rounded the way Dalamud does it, or the backs end up a pixel away from the letters.
    private float Tall(Line l) => MathF.Round(LineHeight(l) * ImGui.GetFontSize());

    private float Rise(Line l) => MathF.Round((Tall(l) - ImGui.GetFontSize()) / 2);

    private static string SyncMarks(string by) =>
        (by.Contains(SyncInside.Lightless), by.Contains(SyncInside.PlayerSync)) switch
        {
            (true, true) => EmojiRenderer.BothSyncsMark,
            (true, false) => EmojiRenderer.LightlessMark,
            (false, true) => EmojiRenderer.SyncMark,
            _ => "",
        };
}
