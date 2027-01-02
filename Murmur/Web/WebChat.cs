using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Lumina.Excel.Sheets;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.Text;
using Murmur.UI;

namespace Murmur.Web;

// What the page shows and sends. The server asks from other threads, and gets its answers from the main one.
public sealed partial class WebChat(Plugin plugin) : IDisposable
{
    public const int LeastPort = 1024,
        MostPort = 65535;
    private const int AtOnce = 80,
        MostText = 4000;
    private static readonly TimeSpan Answers = TimeSpan.FromSeconds(5),
        BetweenSends = TimeSpan.FromSeconds(1);
    private static readonly JsonSerializerOptions Style = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly ConcurrentQueue<System.Action> asked = [];
    private readonly Gate gate = new(() => DateTime.UtcNow);
    private WebServer? server;
    private (int Port, bool OnlyHere) running;
    private int saved;
    private DateTime nextLook;
    private string last = "";

    private readonly StreamView written = new(plugin, "web", true);
    private Pictures pictures = new("", "");

    // More is for the ones that the game window doesn't show.
    private sealed record Chat(
        string Id,
        string Name,
        string Ink,
        int Unread,
        string? Icon,
        string? Number,
        Paint? Paint,
        bool? Flash,
        bool? Waits,
        string? Online,
        bool? Old,
        string? To,
        bool? Mixed,
        string? Folder,
        bool? More
    );

    private sealed record Folder(string Id, string Name, string? Icon, string? Ink, string? LetterInk, bool Closed);

    private sealed record Way(string Id, string Name, string Label, string Ink, string Hint);

    private sealed record Paint(string Ink, string? To, string? Glow, string? GlowTo, bool? Moves);

    private sealed record Look(
        Dictionary<string, string> Colours,
        bool Light,
        float Size,
        bool Rows,
        float Blocks,
        bool LineUp,
        bool BigEmoji,
        bool Collapse,
        bool Animate,
        bool Clock24
    );

    private sealed record State(string Me, bool Sends, Look Look, List<Chat> Chats, List<Folder> Folders, List<Way> Ways);

    private sealed record Said(
        int N,
        long At,
        string Chat,
        int Kind,
        string? Who,
        bool? Mine,
        bool? Ping,
        bool? Flat,
        bool? Right,
        bool? Big,
        bool? Once,
        string? Tag,
        string? MixedTag,
        string TagInk,
        string Ink,
        string Back,
        Paint? Paint,
        List<Run>? Head,
        List<Run> Body,
        List<string>? In,
        int? Of = null,
        bool? Alert = null,
        Said? Other = null
    );

    // Why it isn't running although it should be.
    public string Problem { get; private set; } = "";

    public bool Running => server is not null;

    public int Pages => server?.Watching ?? 0;

    public int Browsers => gate.Count;

    public void Update()
    {
        var c = plugin.Config;
        if (!c.Web)
        {
            Stop();
            Problem = "";
            return;
        }

        if (server is null || running != (c.WebPort, !c.WebAtHome))
            Start();
        while (asked.TryDequeue(out var one))
            one();
        if (DateTime.UtcNow < nextLook)
            return;
        nextLook = DateTime.UtcNow.AddSeconds(0.5);
        if (saved != gate.Changes)
        {
            saved = gate.Changes;
            c.WebKeys = gate.Known();
            plugin.SaveQuietly();
        }

        if (Pages == 0)
        {
            last = "";
            found = null;
            return;
        }

        var now = JsonSerializer.Serialize(Now(), Style);
        if (now == last)
            return;
        last = now;
        server?.Push("state", now);
    }

    private void Start()
    {
        var c = plugin.Config;
        var want = (c.WebPort, !c.WebAtHome);
        // Not again every frame when that didn't work.
        if (Problem.Length > 0 && running == want)
            return;
        Stop();
        (running, Problem) = (want, "");
        if (c.WebCode.Length == 0)
        {
            c.WebCode = Gate.NewCode();
            plugin.SaveQuietly();
        }

        gate.Use(c.WebCode, c.WebKeys);
        pictures = new Pictures(
            Path.Combine(Svc.Interface.AssemblyLocation.DirectoryName!, "Emoji"),
            Path.Combine(Svc.Interface.DalamudAssetDirectory.FullName, "UIRes")
        );
        try
        {
            server = new WebServer(c.WebPort, !c.WebAtHome, gate, Answer, e => Svc.Log.Error(e, "The chat page could not be answered"));
            Svc.Log.Information("The chat page is on at port {Port}, {Where}", c.WebPort, c.WebAtHome ? "home network" : "this PC only");
        }
        catch (SocketException e)
        {
            Problem = e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied
                ? "Something else uses that port. Try another number."
                : "Couldn't start it: " + e.Message;
            Svc.Log.Warning(e, "The chat page could not start");
        }
    }

    private void Stop()
    {
        if (server is null)
            return;
        server.Dispose();
        server = null;
        last = "";
        asked.Clear();
    }

    // Everyone has to type the new one.
    public void NewCode()
    {
        plugin.Config.WebCode = Gate.NewCode();
        SignOutAll();
    }

    public void SignOutAll()
    {
        gate.LeaveAll();
        gate.Use(plugin.Config.WebCode, new Dictionary<string, DateTime>());
        server?.Close();
        plugin.Config.WebKeys = [];
        plugin.Save();
    }

    // Where to open it.
    public List<string> Addresses()
    {
        var port = plugin.Config.WebPort;
        if (!plugin.Config.WebAtHome)
            return [$"http://localhost:{port}"];
        try
        {
            return
            [
                .. NetworkInterface
                    .GetAllNetworkInterfaces()
                    .Where(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .Select(i => i.GetIPProperties())
                    // Virtual ones lead nowhere.
                    .Where(i => i.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                    .SelectMany(i => i.UnicastAddresses)
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && WebServer.IsNear(a.Address))
                    .Select(a => $"http://{a.Address}:{port}"),
            ];
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    public void OnReceived(ChatMessage m)
    {
        if (Pages == 0)
            return;
        var there = Chats().Concat(InFolders()).Where(c => Shows(c, m)).ToList();
        if (there.Count > 0)
            server?.Push(
                "said",
                JsonSerializer.Serialize(
                    Whole(() => View(m) with { Other = View(m, plugin.Config.Layout != Layout.Rows) }) with
                    {
                        In = there,
                        Alert = Alerts(m) ? true : null,
                    },
                    Style
                )
            );
    }

    // Tells, mentions, and the chats that flash in the game.
    private bool Alerts(ChatMessage m) => !m.Mine && m.Of is null && (m.Mention || Convs.IsTell(m.Conv) || plugin.CanFlash(m.Conv));

    // Everything is numbered anew, as after logging in with someone else.
    public void StartOver() => server?.Push("again", "{}");

    private async Task<WebServer.Reply> Answer(WebServer.Request r)
    {
        try
        {
            return (r.Method, r.Path) switch
            {
                ("GET", "/api/state") => WebServer.Json(await Ask(() => JsonSerializer.Serialize(Now(), Style))),
                ("GET", "/api/messages") => WebServer.Json(
                    await Ask(() =>
                        Messages(
                            r.Query.GetValueOrDefault("chat", ""),
                            int.TryParse(r.Query.GetValueOrDefault("before"), out var n) ? n : null,
                            r.Query.GetValueOrDefault("rows") is { } rows ? rows == "1" : null
                        )
                    )
                ),
                ("GET", "/api/people") => WebServer.Json(await Ask(() => Whole(() => PeopleNow(r.Query)))),
                ("POST", "/api/suggest") => WebServer.Json(
                    await Ask(() => Whole(() => Suggest(Text(r.Body, "head"), Flag(r.Body, "asked"))))
                ),
                ("POST", "/api/search") => await Search(r.Body),
                ("GET", "/api/icons") => pictures.IconFont(),
                ("GET", "/api/letters") => pictures.TextFont(),
                ("GET", "/api/emoji") => Pictures.AllEmoji,
                ("GET", "/api/picture") when r.Query.TryGetValue("emoji", out var file) => pictures.Emoji(file),
                ("GET", "/api/picture") when r.Query.TryGetValue("icon", out var id) => pictures.Icon(id),
                ("GET", "/api/picture") when r.Query.TryGetValue("status", out var status) => pictures.Status(status),
                ("GET", "/api/picture") when r.Query.TryGetValue("plugin", out var which) => Pictures.Plugin(
                    await Ask(() => IconOf(which))
                ),
                ("POST", "/api/read") => WebServer.Json(await Ask(() => Read(Text(r.Body, "chat")))),
                ("POST", "/api/send") => WebServer.Json(
                    await Ask(() => Send(Text(r.Body, "to"), Text(r.Body, "text"), Number(r.Body, "sent")))
                ),
                _ => WebServer.Json("""{"error":"Not here"}""", 404),
            };
        }
        catch (TimeoutException)
        {
            return WebServer.Json("""{"error":"The game is busy"}""", 503);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return WebServer.Json("""{"error":"Bad request"}""", 400);
        }
    }

    private Task<string> Ask(Func<string> what)
    {
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        asked.Enqueue(() =>
        {
            // Nobody waits for it any more. A message must not be sent after its page said that it wasn't.
            if (done.Task.IsCompleted)
                return;
            try
            {
                done.TrySetResult(what());
            }
            catch (Exception e)
            {
                done.TrySetException(e);
            }
        });
        _ = Task.Delay(Answers).ContinueWith(_ => done.TrySetException(new TimeoutException()), TaskScheduler.Default);
        return done.Task;
    }

    private static string Text(byte[] body, string name)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty(name).GetString() ?? "";
    }

    private static int Number(byte[] body, string name)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.TryGetProperty(name, out var n) && n.TryGetInt32(out var i) ? Math.Clamp(i, 0, 99) : 0;
    }

    private static bool Flag(byte[] body, string name)
    {
        using var json = JsonDocument.Parse(body);
        return json.RootElement.TryGetProperty(name, out var given) && given.ValueKind == JsonValueKind.True;
    }

    private IEnumerable<string> Chats()
    {
        yield return Convs.Home;
        foreach (var t in plugin.Config.Tabs)
            yield return t.Id;
        yield return Convs.Near;
        yield return Convs.Party;
        yield return Convs.Company;
        foreach (var c in plugin.Linkshells)
            yield return c;
        yield return Convs.Novice;
        yield return Convs.Pvp;
        foreach (var c in plugin.ShownTells())
            yield return c;
        yield return Convs.Mentions;
        if (plugin.Store.Get(Convs.Pinned).Count > 0)
            yield return Convs.Pinned;
        yield return Convs.Alerts;
        yield return Convs.Log;
        if (plugin.Config.Battle != BattleScope.Off)
            yield return Convs.Battle;
    }

    // Everything in a folder together, as in the game window.
    private IEnumerable<string> InFolders() => plugin.Config.Folders.Append(plugin.Config.Tells).Select(f => f.Key());

    private bool Has(string chat) => Chats().Concat(InFolders()).Contains(chat);

    // With the whole names, also while they are hidden in the game: that is for screenshots.
    private static T Whole<T>(Func<T> what)
    {
        var was = Names.Mask.On;
        Names.Mask.On = false;
        try
        {
            return what();
        }
        finally
        {
            Names.Mask.On = was;
        }
    }

    // In the order of the game window, with tells that are in no folder in one of their own. After that, whatever
    // the game window doesn't show.
    private (List<Chat> Chats, List<Folder> Folders) Tabs()
    {
        var all = Chats().ToList();
        var there = plugin.Window.Ordered().Where(all.Contains).ToList();
        var (folders, own) = (plugin.Config.Folders.ToList(), plugin.Config.Tells);
        var loose = all.Where(c => Convs.IsTell(c) && TabFolders.Of(folders, c) is null).ToList();
        if (plugin.TellsAtHome)
            all.RemoveAll(loose.Contains);
        else if (loose.Count > 0)
            folders.Add(
                new TabFolder
                {
                    Id = own.Id,
                    Name = own.Name,
                    Icon = own.Icon,
                    Colour = own.Colour != 0 ? own.Colour : plugin.Theme.Colour(Convs.AnyTell),
                    Folded = plugin.Config.TellFolder && own.Folded,
                    Tabs = loose,
                }
            );
        there.AddRange(all.Where(c => Convs.IsTell(c) && !there.Contains(c)));
        var rows = TabFolders.Rows(there, folders).Where(r => !r.IsHead).ToList();
        var chats = rows.ConvertAll(r => Of(r.Conv, r.Folder?.Id, false));
        chats.AddRange(all.Except(rows.Select(r => r.Conv)).Select(c => Of(c, null, true)));
        return (chats, folders.ConvertAll(Of));
    }

    private Chat Of(string conv, string? folder, bool more)
    {
        var (t, tell) = (plugin.Theme, Convs.IsTell(conv));
        var name = Names.Of(conv);
        var dot = plugin.Window.Dot(conv);
        return new Chat(
            conv,
            name,
            Hex(t.Colour(Names.ColourOf(conv))),
            plugin.Unseen(conv),
            tell ? null : Run.Letter(Names.Icon(conv)),
            Convs.IsLinkshell(conv) ? conv[2..] : null,
            tell ? Of(t.NamePaint(name, t.Colour(conv), t.Colour(conv))) : null,
            plugin.Flashes(conv) ? true : null,
            plugin.Unanswered(conv) ? true : null,
            dot.Is == Presence.Unknown ? null : dot.Is.ToString().ToLowerInvariant(),
            dot.Is != Presence.Unknown && !dot.Fresh ? true : null,
            Names.ReplyTarget(conv) is { } to ? IdOf(to) : null,
            conv is Convs.Home or Convs.Mentions or Convs.Pinned || Convs.IsTab(conv) ? true : null,
            folder,
            more ? true : null
        );
    }

    private Folder Of(TabFolder f) =>
        new(
            f.Id,
            f.Name,
            f.Icon != 0 ? Run.Letter((Dalamud.Interface.FontAwesomeIcon)f.Icon) : null,
            f.Colour != 0 ? Hex(f.Colour) : null,
            f.Colour != 0 ? Hex(Theme.InkOn(f.Colour)) : null,
            f.Folded
        );

    private static Paint Of(NameArt.Paint p) =>
        new(
            Hex(p.Colour),
            p.To == 0 ? null : Hex(p.To),
            p.Glow == 0 ? null : Hex(p.Glow),
            p.Glow == 0 || p.GlowTo == p.Glow ? null : Hex(p.GlowTo),
            p.Moves && !p.Plain ? true : null
        );

    private bool Shows(string chat, ChatMessage m) =>
        chat == Convs.Mentions ? MessageStore.IsMention(m) : chat != Convs.Pinned && plugin.Store.Covers(chat, m.Conv, m.Kind);

    private string IconOf(string mark) =>
        int.TryParse(mark, out var n) && plugin.EmojiArt.PluginOf(n) is { } p ? p.Picture ?? plugin.PluginArt.Of(p.Id) ?? "" : "";

    private State Now() => Whole(Everything);

    private State Everything()
    {
        var t = plugin.Theme;
        if (plugin.Character.Length == 0)
            return new State("", false, LookOf(t), [], [], []);
        List<Way> ways =
        [
            .. new[] { Target.Say, new(Chan.Yell), new(Chan.Shout), new(Chan.Party), new(Chan.Alliance), new(Chan.FreeCompany) }.Select(
                WayTo
            ),
            .. plugin.Linkshells.Select(c => WayTo(Convs.ReplyTarget(c)!)),
            WayTo(new(Chan.Novice)),
            WayTo(new(Chan.PvpTeam)),
        ];
        var (chats, folders) = Tabs();
        return new State(plugin.PlayerName, plugin.Config.WebSends, LookOf(t), chats, folders, ways);

        Way WayTo(Target to) => new(IdOf(to), Names.Of(to), Names.Label(to), Hex(t.Colour(to)), Names.Hint(to));
    }

    private Look LookOf(Theme t)
    {
        var c = plugin.Config;
        return new Look(
            new()
            {
                ["bg"] = Hex(t.Bg),
                ["side"] = Hex(t.Side),
                ["raise"] = Hex(t.Raise),
                ["line"] = Hex(t.Line),
                ["ink"] = Hex(t.Ink),
                ["dim"] = Hex(t.Dim),
                ["accent"] = Hex(t.Accent),
                ["on"] = Hex(t.On),
                ["link"] = Hex(t.Link),
                ["tell"] = Hex(t.Colour("tell:")),
                ["asleep"] = Hex(plugin.Theme.Away),
                ["occupied"] = Hex(plugin.Theme.Busy),
                ["posing"] = Hex(plugin.Theme.Posing),
                ["friend"] = Hex(plugin.EmojiArt.FriendColour),
                ["company"] = Hex(plugin.EmojiArt.CompanyColour),
                ["player"] = Hex(plugin.EmojiArt.SyncColour),
                ["lightless"] = Hex(plugin.EmojiArt.LightlessColour),
            },
            t.Light,
            MathF.Round(c.FontSizePt * 4 / 3),
            c.Layout == Layout.Rows,
            c.BlockOpacity,
            c.LineUp,
            c.BigEmoji,
            c.CollapseRepeats,
            c.Animate,
            c.Clock24
        );
    }

    private static string Hex(uint c) => $"#{c & 255:x2}{(c >> 8) & 255:x2}{(c >> 16) & 255:x2}";

    private static string IdOf(Target t) =>
        t.Chan is Chan.Say or Chan.Yell or Chan.Shout or Chan.Alliance ? t.Chan.ToString().ToLowerInvariant() : t.Conv;

    [GeneratedRegex(@"^tell:[\p{L}'\-]{2,15} [\p{L}'\-]{2,15}@\p{L}{2,20}$")]
    private static partial Regex Person();

    private Target? TargetOf(string id) =>
        id switch
        {
            "say" => Target.Say,
            "yell" => new Target(Chan.Yell),
            "shout" => new Target(Chan.Shout),
            "alliance" => new Target(Chan.Alliance),
            Convs.Party or Convs.Company or Convs.Novice or Convs.Pvp => Convs.ReplyTarget(id),
            _ when Convs.IsLinkshell(id) => plugin.Linkshells.Contains(id) ? Convs.ReplyTarget(id) : null,
            _ when Person().IsMatch(id) => Convs.ReplyTarget(id),
            _ => null,
        };

    private string Messages(string chat, int? before, bool? rows) => Whole(() => Page(chat, before, rows));

    private string Page(string chat, int? before, bool? rows)
    {
        if (!Has(chat))
            return JsonSerializer.Serialize(new { messages = Array.Empty<Said>(), more = false }, Style);
        var all = plugin.Store.Get(chat);
        var end = all.Count;
        if (before is { } n)
            while (end > 0 && all[end - 1].Number >= n)
                end--;
        var found = new List<Said>();
        var at = end - 1;
        for (; at >= 0 && found.Count < AtOnce; at--)
            if (!plugin.IsMuted(all[at]))
                found.Add(View(all[at], rows));
        found.Reverse();
        return JsonSerializer.Serialize(new { messages = found, more = at >= 0 }, Style);
    }

    // In the layout of the game window, or in the one that a page has picked.
    private Said View(ChatMessage m, bool? rows)
    {
        written.Rows = rows;
        try
        {
            return View(m);
        }
        finally
        {
            written.Rows = null;
        }
    }

    private Said View(ChatMessage m)
    {
        // A translation comes under what it translates, or in a block like that one's if the page doesn't have it.
        if (m is { Translation: not null, Of: { } of })
            return View(of) with
            {
                N = m.Number,
                At = new DateTimeOffset(m.Time).ToUnixTimeMilliseconds(),
                Mine = null,
                Ping = null,
                Big = null,
                Body = Run.Read(written.WriteUnder(m), [], _ => 0xFFFFFFFF),
                Of = of.Number,
            };
        var w = written.Write(m);
        var light = (w.Right ? Theme.Bright(w.Back) > 0.45f : plugin.Theme.Light) ? 1 : 0;
        var head = Run.Read(w.Head, [], Colour);
        return new Said(
            m.Number,
            new DateTimeOffset(m.Time).ToUnixTimeMilliseconds(),
            m.Conv,
            (int)m.Type,
            m.HasSender ? $"{m.Name}@{m.World}" : null,
            m.Mine ? true : null,
            m.Mention ? true : null,
            w.Flat ? true : null,
            w.Right ? true : null,
            w.Big && plugin.Config.BigEmoji ? true : null,
            m.Rolls is not null ? true : null,
            w.Tag.Length > 0 ? w.Tag : null,
            w.MixedTag.Length > 0 ? w.MixedTag : null,
            Hex(w.TagInk),
            Hex(w.Ink),
            Hex(w.Back),
            head.Count > 0 ? Of(plugin.Theme.NamePaint(m.Name, plugin.Theme.Accent, w.Ink, m.Job)) : null,
            head.Count > 0 ? head : null,
            Run.Read(w.Body, w.Urls, Colour),
            null
        );

        // The game has one set of colours for dark windows and one for light.
        uint Colour(uint id) =>
            Svc.Data.GetExcelSheet<UIColor>().GetRowOrDefault(id) is { } c ? (light == 1 ? c.Light : c.Dark) : 0xFFFFFFFF;
    }

    private string Read(string chat)
    {
        if (!Has(chat))
            return "{}";
        plugin.Store.MarkRead(chat);
        plugin.Unnoticed.Opened(chat);
        plugin.Previews.Seen(chat);
        return "{}";
    }

    [GeneratedRegex(@"^/(em|me|emote) +\S")]
    private static partial Regex Emote();

    private const string OnlyThese = "Only channels and emotes work from here";

    // To is where it goes from now on, and rest what is still to be sent of a long one.
    private string Send(string to, string text, int sent)
    {
        string Error(string error) =>
            JsonSerializer.Serialize(
                new
                {
                    error,
                    to,
                    rest = text,
                    sent,
                }
            );

        if (!plugin.Config.WebSends)
            return Error("Sending is off in the settings");
        if (plugin.Character.Length == 0)
            return Error("You aren't logged in");
        // As it will be sent, so that nothing turns into a command later.
        var line = string.Concat(Emoji.ToShortcodes(text.TrimStart('\r', '\n').ReplaceLineEndings(" ")).Where(c => !char.IsControl(c)))
            .TrimEnd();
        if (plugin.Config.CatsFound && plugin.Cats.Asks(line, out _, out _))
            line = plugin.Cats.Turn(line, sent, CatMode.Off);
        if (plugin.Outbox.MeansCommand(line, sent) || !Game.Outbox.IsCommand(line.TrimStart()))
            line = line.TrimStart();
        if (line.Length == 0)
            return Error("There's nothing to send");
        if (line.Length > MostText)
            return Error("That's too long");

        var target = TargetOf(to);
        var emote = Emote().IsMatch(line) || IsEmote(line);
        if (line[0] == '/' && !emote)
        {
            line = plugin.Outbox.Addressed(line, target, out var nobody);
            if (nobody is not null)
                return Error(nobody);
            var r = CommandParser.Parse(line + " ");
            var other =
                r.Kind == CommandParser.Kind.Reply && plugin.Actions.ReplyTo() is { } who
                    ? new Target(Chan.Tell, 0, who.Name, who.World)
                    : r.Target;
            if (other is null || TargetOf(IdOf(other)) is not { } known)
                return Error(OnlyThese);
            (target, to, line, sent) = (known, IdOf(known), r.Rest.Trim(), 0);
            if (line.Length == 0)
                return JsonSerializer.Serialize(
                    new
                    {
                        to,
                        rest = "",
                        sent = 0,
                    }
                );
            if (line[0] == '/')
                return Error(OnlyThese);
        }

        if (target is null)
            return Error("Pick a channel first");
        if (DateTime.UtcNow - plugin.Outbox.LastSent < BetweenSends)
            return Error("Wait a second");
        var parts = plugin.Outbox.Parts(line, target, sent);
        var first = plugin.Config.NumberParts && !emote ? Splitter.Number(parts[0], sent + 1, sent + parts.Count) : parts[0];
        if (plugin.Outbox.Send(first, target) is { } problem)
            return Error(problem);
        plugin.Online.Wrote(target);
        return JsonSerializer.Serialize(
            new
            {
                to,
                rest = string.Join(" ", parts.Skip(1)),
                sent = parts.Count > 1 ? sent + 1 : 0,
            }
        );
    }

    public void Dispose()
    {
        logs.Dispose();
        Stop();
    }
}
