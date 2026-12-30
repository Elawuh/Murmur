using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.UI;

namespace Murmur.Web;

// What the page shows and sends. The server asks from other threads, and gets its answers from the main one.
public sealed partial class WebChat(Plugin plugin) : IDisposable
{
    public const int LeastPort = 1024,
        MostPort = 65535;
    private const int AtOnce = 80,
        MostText = 4000,
        MostTells = 30;
    private static readonly TimeSpan Answers = TimeSpan.FromSeconds(5),
        BetweenSends = TimeSpan.FromSeconds(1);
    private static readonly JsonSerializerOptions Style = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly ConcurrentQueue<System.Action> asked = [];
    private readonly Gate gate = new(() => DateTime.Now);
    private WebServer? server;
    private (int Port, bool OnlyHere) running;
    private int saved;
    private DateTime nextLook;
    private string last = "";

    private sealed record Chat(string Id, string Name, string Ink, int Unread, string? To, bool? Mixed);

    private sealed record Way(string Id, string Name, string Ink);

    private sealed record State(string Me, bool Clock24, bool Sends, Dictionary<string, string> Look, List<Chat> Chats, List<Way> Ways);

    private sealed record Said(
        int N,
        long At,
        string Chat,
        string? By,
        string? World,
        string? ByInk,
        bool? Mine,
        bool? Ping,
        string? Tag,
        string Ink,
        string Text,
        List<string>? In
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
        if (DateTime.Now < nextLook)
            return;
        nextLook = DateTime.Now.AddSeconds(0.5);
        if (saved != gate.Changes)
        {
            saved = gate.Changes;
            c.WebKeys = gate.Known();
            plugin.SaveQuietly();
        }

        if (Pages == 0)
        {
            last = "";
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
        var there = Chats().Where(c => Shows(c, m)).ToList();
        if (there.Count > 0)
            server?.Push("said", JsonSerializer.Serialize(View(m) with { In = there }, Style));
    }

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
                            int.TryParse(r.Query.GetValueOrDefault("before"), out var n) ? n : null
                        )
                    )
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
        foreach (var c in plugin.Store.Tells.Where(c => !plugin.IsMuted(c)).Take(MostTells))
            yield return c;
        yield return Convs.Mentions;
        yield return Convs.Alerts;
        yield return Convs.Log;
        yield return Convs.Battle;
    }

    private bool Shows(string chat, ChatMessage m) =>
        chat == Convs.Mentions ? MessageStore.IsMention(m) : plugin.Store.Covers(chat, m.Conv, m.Kind);

    private State Now()
    {
        var t = plugin.Theme;
        if (plugin.Character.Length == 0)
            return new State("", plugin.Config.Clock24, false, Look(t), [], []);
        List<Way> ways =
        [
            .. new[] { Target.Say, new(Chan.Yell), new(Chan.Shout), new(Chan.Party), new(Chan.Alliance), new(Chan.FreeCompany) }.Select(Of),
            .. plugin.Linkshells.Select(c => Of(Convs.ReplyTarget(c)!)),
            Of(new(Chan.Novice)),
            Of(new(Chan.PvpTeam)),
        ];
        return new State(
            plugin.PlayerName,
            plugin.Config.Clock24,
            plugin.Config.WebSends,
            Look(t),
            Chats()
                .Select(c => new Chat(
                    c,
                    Title(c),
                    Hex(t.Colour(Names.ColourOf(c))),
                    plugin.Store.Unread(c),
                    Names.ReplyTarget(c) is { } to ? IdOf(to) : null,
                    c is Convs.Home or Convs.Mentions || Convs.IsTab(c) ? true : null
                ))
                .ToList(),
            ways
        );

        Way Of(Target to) =>
            new(
                IdOf(to),
                to.Chan is Chan.Say or Chan.Yell or Chan.Shout or Chan.Alliance ? to.Chan.ToString() : Title(to.Conv),
                Hex(t.Colour(to))
            );
    }

    private static Dictionary<string, string> Look(Theme t) =>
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
        };

    private static string Hex(uint c) => $"#{c & 255:x2}{(c >> 8) & 255:x2}{(c >> 16) & 255:x2}";

    // With the whole names, also while they are hidden in the game: that is for screenshots.
    private static string Title(string conv) =>
        Convs.IsTell(conv) ? Convs.ReplyTarget(conv)!.Name
        : Convs.IsLinkshell(conv) && Names.LinkshellName(conv) is { Length: > 0 } name ? name
        : Names.Of(conv);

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

    private string Messages(string chat, int? before)
    {
        if (!Chats().Contains(chat))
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
                found.Add(View(all[at]));
        found.Reverse();
        return JsonSerializer.Serialize(new { messages = found, more = at >= 0 }, Style);
    }

    private Said View(ChatMessage m)
    {
        var t = plugin.Theme;
        var text = Readable(m.Text);
        return new Said(
            m.Number,
            new DateTimeOffset(m.Time).ToUnixTimeMilliseconds(),
            m.Conv,
            m.HasSender ? m.Name : null,
            m.HasSender && m.World != plugin.HomeWorld && m.World.Length > 0 ? m.World : null,
            m.HasSender ? Hex(t.NameColour(m.Name)) : null,
            m.Mine ? true : null,
            m.Mention ? true : null,
            TagOf(m),
            Hex(t.Colour(m.Conv, m.Type)),
            m.IsOwnEmote ? $"{m.Name} {text}" : text,
            null
        );
    }

    private static string? TagOf(ChatMessage m) =>
        Convs.IsTell(m.Conv)
            ? m.Mine
                ? "To " + Title(m.Conv)
                : "Tell"
            : Convs.IsLinkshell(m.Conv)
                ? Title(m.Conv)
                : Convs.IsEvents(m.Conv) || m.Type is XivChatType.Say or XivChatType.StandardEmote or XivChatType.CustomEmote
                    ? null
                    : Convs.ReplyTarget(m.Conv, m.Type)?.Label;

    // The game's own symbols are only in the game's font, and emoji are written by their names.
    public static string Readable(string text)
    {
        var to = new StringBuilder(text.Length);
        var bytes = Encoding.UTF8.GetBytes(text);
        for (var i = 0; i < bytes.Length; )
        {
            if (bytes[i] == ':' && Emoji.Match(bytes.AsSpan(i), out var file) is > 0 and var length)
            {
                foreach (var part in file.Split('-'))
                    to.Append(char.ConvertFromUtf32(Convert.ToInt32(part, 16)));
                i += length;
                continue;
            }

            Rune.DecodeFromUtf8(bytes.AsSpan(i), out var rune, out var used);
            i += Math.Max(1, used);
            to.Append(
                rune.Value switch
                {
                    0xE03C => "HQ",
                    0xE03D => "Collectable",
                    0xE040 => "【",
                    0xE041 => "】",
                    0xE05D => "✿",
                    0xE0BB => "→ ",
                    >= 0xE071 and <= 0xE08A => ((char)('A' + rune.Value - 0xE071)).ToString(),
                    >= 0xE090 and <= 0xE0AE => (rune.Value - 0xE090 + 1).ToString(),
                    >= 0xE000 and <= 0xF8FF => "▫",
                    _ => rune.ToString(),
                }
            );
        }

        return to.ToString();
    }

    private string Read(string chat)
    {
        if (!Chats().Contains(chat))
            return "{}";
        plugin.Store.MarkRead(chat);
        plugin.Unnoticed.Opened(chat);
        plugin.Previews.Seen(chat);
        return "{}";
    }

    [GeneratedRegex(@"^/(em|me|emote) +\S")]
    private static partial Regex Emote();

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
        var line = string.Concat(Emoji.ToShortcodes(text.ReplaceLineEndings(" ")).Where(c => !char.IsControl(c))).Trim();
        if (line.Length == 0)
            return Error("There's nothing to send");
        if (line.Length > MostText)
            return Error("That's too long");

        var target = TargetOf(to);
        var emote = Emote().IsMatch(line);
        if (line[0] == '/' && !emote)
        {
            var r = CommandParser.Parse(line + " ");
            var other =
                r.Kind == CommandParser.Kind.Reply && plugin.Actions.ReplyTo() is { } who
                    ? new Target(Chan.Tell, 0, who.Name, who.World)
                    : r.Target;
            if (other is null || TargetOf(IdOf(other)) is not { } known)
                return Error("Only channels and /em work from here");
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
                return Error("Only channels and /em work from here");
        }

        if (target is null)
            return Error("Pick a channel first");
        if (DateTime.Now - plugin.Outbox.LastSent < BetweenSends)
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

    public void Dispose() => Stop();
}
