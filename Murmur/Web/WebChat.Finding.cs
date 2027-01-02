using System.Text.Json;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.Web;

// What someone looks for on the page: words while typing, saved messages, and people.
public sealed partial class WebChat
{
    private const int MostOffers = 30,
        MostHead = 500;
    private static readonly TimeSpan Searching = TimeSpan.FromSeconds(30);

    private sealed record Offer(string Label, string? Detail, string Insert, string? Emoji);

    private sealed record Someone(
        string Who,
        string Name,
        string? World,
        Paint Paint,
        string? Far,
        List<string>? Marks,
        List<Doing>? Doing,
        string? Online,
        string? Place
    );

    private sealed record Doing(uint Id, string Name);

    // Members of one that is folded are left out.
    private sealed record Crowd(string Id, string Name, string? Count, string? Note, bool? Busy, IEnumerable<Someone>? People);

    private sealed record Wanted(string Words, string Who, string Character, int Epoch);

    private readonly LogReader logs = new(plugin.History);
    private Completer? completer;
    private (List<CommandEntry> All, DateTime At) commands = ([], default);
    private int searches;
    private (Wanted For, List<ChatMessage> All)? found;

    // Only emotes the character has, by themselves or without the line in chat.
    private bool IsEmote(string line) =>
        line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_] or [_, "motion"]
        && plugin.Actions.EmoteOf(line) is { } e
        && GameActions.Unlocked(e);

    // Only what can be sent from the page.
    private List<CommandEntry> Commands()
    {
        if (DateTime.UtcNow - commands.At < TimeSpan.FromMinutes(1))
            return commands.All;
        var has = plugin.Actions.Emotes().Where(GameActions.Unlocked).Select(e => e.Name).ToHashSet();
        commands = (
            [
                .. plugin
                    .Actions.Commands()
                    .Where(c =>
                        c.IsEmote
                            ? has.Contains(c.Detail)
                            : c.Name is "/t" or "/tell" or "/r" or "/reply" or "/em" or "/me" or "/emote"
                                || (CommandParser.Parse(c.Name + " ").Target is { } to && to.Chan != Chan.Echo)
                    ),
            ],
            DateTime.UtcNow
        );
        return commands.All;
    }

    private string Suggest(string head, bool asked)
    {
        if (head.Length is 0 or > MostHead || plugin.Character.Length == 0)
            return """{"start":0,"items":[]}""";
        completer ??= new Completer(plugin.Phrases, Commands, plugin.Window.Input.People, nicknames: plugin.Nicknames.Of);
        var (start, items) = completer.Find(head, asked);
        return JsonSerializer.Serialize(
            new
            {
                start,
                items = items
                    .Take(MostOffers)
                    .Select(s =>
                        s.Kind == SuggestKind.Emoji
                            ? new Offer(s.Detail, null, s.Insert, s.Label)
                            : new Offer(s.Label, s.Detail.Length > 0 ? s.Detail : null, s.Insert, null)
                    ),
            },
            Style
        );
    }

    // Skip is how many of the newest are on the page already. A newer search ends the ones before.
    private async Task<WebServer.Reply> Search(byte[] body)
    {
        var (words, who) = (Text(body, "words").Trim(), Text(body, "who"));
        var (skip, rows) = (Math.Clamp(Count(body, "skip"), 0, LogReader.Most), Flag(body, "rows"));
        var mine = 0;
        await Ask(() =>
        {
            mine = Begin(words, who, skip > 0);
            return "";
        });
        for (var until = DateTime.UtcNow + Searching; DateTime.UtcNow < until; await Task.Delay(50))
            if (await Ask(() => Whole(() => Results(mine, skip, rows))) is { Length: > 0 } got)
                return WebServer.Json(got);
        throw new TimeoutException();
    }

    private static int Count(byte[] body, string name)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.TryGetProperty(name, out var n) && n.TryGetInt32(out var i) ? i : 0;
    }

    private int Begin(string words, string who, bool further)
    {
        searches++;
        var what = new Wanted(words, who, plugin.Character, plugin.Store.Epoch);
        // The next part of the same.
        if (further && found?.For == what)
            return searches;
        found = null;
        looking = what;
        var at = who.LastIndexOf('@');
        logs.Start(
            new LogReader.Query(
                plugin.Character,
                default,
                words,
                new HashSet<string>(),
                at > 0 ? new LogReader.Person(who[..at], who[(at + 1)..]) : null
            )
            {
                Everyone = false,
                Named = plugin.Nicknames.Like(words),
            }
        );
        return searches;
    }

    private Wanted? looking;

    private string Results(int mine, int skip, bool rows)
    {
        if (mine != searches)
            return """{"stale":true}""";
        if (found is null)
        {
            var r = logs.Take();
            if (logs.Busy)
                return "";
            found = (looking!, r?.Messages.Where(m => !plugin.IsMuted(m)).ToList() ?? []);
        }

        var all = found.Value.All;
        var end = Math.Max(0, all.Count - skip);
        var from = Math.Max(0, end - AtOnce);
        return JsonSerializer.Serialize(
            new
            {
                messages = all[from..end].ConvertAll(m => View(m, rows)),
                more = from > 0,
                saves = plugin.Config.SaveHistory || all.Count > 0,
            },
            Style
        );
    }

    // Asks for all of them when the list is opened, and for one that gets unfolded.
    private string PeopleNow(IReadOnlyDictionary<string, string> wants)
    {
        var (t, r) = (plugin.Theme, plugin.Roster);
        if (plugin.Character.Length == 0)
            return """{"around":[],"groups":[]}""";
        var open = wants.GetValueOrDefault("open", "").Split(',');
        var (ask, now, offline) = (wants.GetValueOrDefault("ask", ""), wants.ContainsKey("now"), wants.ContainsKey("offline"));
        if (ask == "1" || now)
            r.Want(r.Groups().OrderByDescending(open.Contains), now);
        else if (r.Groups().Contains(ask))
            r.First(ask);

        var around = plugin
            .Neighbours.Sorted(plugin.Config.AroundSort)
            .OrderByDescending(p =>
                plugin.Config.FriendsFirst
                && (plugin.People.IsFriend(p.Name, p.World) || plugin.People.SyncedBy(p.Name, p.World).Length > 0)
            )
            .Select(p =>
                Of(p.Name, p.World) with
                {
                    Far = $"{p.Distance:0} y",
                    Marks = Marks(p.Name, p.World),
                    Doing = DoingOf(p.Is, p.States),
                }
            );
        var groups = r.Groups().Select(g => Group(g, open.Contains(g))).ToList();
        return JsonSerializer.Serialize(new { around, groups }, Style);

        Crowd Group(string id, bool unfolded)
        {
            r.Need(id);
            var all = r.Of(id);
            return new Crowd(
                id,
                Roster.Called(id),
                r.Number(id) is { Length: > 0 } number ? number : null,
                unfolded && r.Note(id, offline) is { Length: > 0 } note ? note : null,
                r.Waits(id) ? true : null,
                unfolded
                    ? all
                        ?.Of(offline)
                        .Select(m =>
                            Of(m.Name, m.World) with
                            {
                                World = null,
                                Online = m.Is.ToString().ToLowerInvariant(),
                                Doing = DoingOf(m.Is, m.States),
                                Place = m.Where.Length > 0 ? m.Where : null,
                            }
                        )
                    : null
            );
        }

        Someone Of(string name, string world) =>
            new(
                $"{name}@{world}",
                plugin.Nicknames.Of(name, world) is { Length: > 0 } nickname ? UI.Names.Called(nickname, name) : name,
                world == plugin.HomeWorld ? null : world,
                WebChat.Of(t.NamePaint(name, t.Ink)),
                null,
                null,
                null,
                null,
                null
            );
    }

    private List<Doing>? DoingOf(Presence now, ulong states) =>
        UI.StatusLook.Of(now, states, plugin.Config) is { Count: > 0 } all
            ? all.Select(s => new Doing(s, UI.StatusLook.Called(s))).ToList()
            : null;

    private List<string>? Marks(string name, string world)
    {
        var (c, marks) = (plugin.Config, new List<string>());
        if (c.ListFriend && plugin.People.IsFriend(name, world))
            marks.Add("friend");
        if (c.ListCompany && plugin.People.IsCompany(name, world))
            marks.Add("company");
        if (c.ListFinder && plugin.PairStats.IsFinder(name, world))
            marks.Add("finder");
        if (c.ListSync && plugin.People.SyncedBy(name, world) is { Length: > 0 } by)
            marks.Add(
                !by.Contains(SyncInside.Lightless) ? "player"
                : by.Contains(SyncInside.PlayerSync) ? "both"
                : "lightless"
            );
        return marks.Count > 0 ? marks : null;
    }
}
