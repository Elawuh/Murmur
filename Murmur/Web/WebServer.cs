using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Murmur.Web;

// A small web server for the chat page. Windows' own one needs administrator rights to be reached from another device.
// Everything but the empty page and the passcode needs a key from the gate.
public sealed class WebServer : IDisposable
{
    public sealed record Request(string Method, string Path, IReadOnlyDictionary<string, string> Query, byte[] Body);

    public sealed record Reply(int Status, string Type, byte[] Body)
    {
        public string Cookie { get; init; } = "";

        // Pictures and fonts, which the browser may keep.
        public bool Keep { get; init; }

        // Sent from there instead of the body, for large ones.
        public string File { get; init; } = "";
    }

    private sealed record Head(string Method, string Path, Dictionary<string, string> Query, Dictionary<string, string> Headers);

    private sealed record Watcher(string Key, Channel<string> Waiting, CancellationTokenSource Stop);

    private const int MostHead = 16 * 1024,
        MostBody = 32 * 1024,
        MostGuests = 48,
        MostWaiting = 300,
        Piece = 16 * 1024;
    private const string CookieName = "murmur";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10),
        Pulse = TimeSpan.FromSeconds(15);

    private static readonly Dictionary<string, (string Type, byte[] Body)> Files = new()
    {
        ["/"] = ("text/html; charset=utf-8", Load("page.html")),
        ["/page.css"] = ("text/css; charset=utf-8", Load("page.css")),
        ["/page.js"] = ("text/javascript; charset=utf-8", Load("page.js")),
        ["/worker.js"] = ("text/javascript; charset=utf-8", Load("page.worker.js")),
        ["/page.json"] = ("application/manifest+json; charset=utf-8", Load("page.json")),
        ["/page.png"] = ("image/png", Load("page.png")),
        ["/page.big.png"] = ("image/png", Load("page.big.png")),
        ["/page.full.png"] = ("image/png", Load("page.full.png")),
    };

    private readonly Gate gate;
    private readonly Func<Request, Task<Reply>> answer;
    private readonly Action<Exception> fail;
    private readonly TcpListener listener;

    // This PC again, by its newer address: Windows tries that one first for "localhost", and waits before the other.
    private readonly TcpListener? beside;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim room = new(MostGuests);
    private readonly Lock watch = new();
    private readonly List<Watcher> watchers = [];

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    // Pages that are open right now.
    public int Watching
    {
        get
        {
            lock (watch)
                return watchers.Count;
        }
    }

    public WebServer(int port, bool onlyHere, Gate gate, Func<Request, Task<Reply>> answer, Action<Exception> fail)
    {
        (this.gate, this.answer, this.fail) = (gate, answer, fail);
        listener = new TcpListener(onlyHere ? IPAddress.Loopback : IPAddress.Any, port) { ExclusiveAddressUse = true };
        listener.Start(16);
        try
        {
            beside = new TcpListener(IPAddress.IPv6Loopback, Port) { ExclusiveAddressUse = true };
            beside.Start(16);
        }
        catch (SocketException)
        {
            // Turned off on this PC, or taken. It works without, only slower.
            beside?.Dispose();
            beside = null;
        }

        _ = Task.Run(() => Accept(listener));
        if (beside is not null)
            _ = Task.Run(() => Accept(beside));
    }

    private static byte[] Load(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Murmur.web." + name)!;
        using var to = new MemoryStream();
        s.CopyTo(to);
        return to.ToArray();
    }

    public static Reply Json(string json, int status = 200) => new(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));

    private static Reply Says(int status, string error) => Json(JsonSerializer.Serialize(new { error }), status);

    // To every page that is open.
    public void Push(string kind, string json)
    {
        lock (watch)
            foreach (var w in watchers)
                // One that can't keep up starts over.
                if (!w.Waiting.Writer.TryWrite($"event: {kind}\ndata: {json}\n\n"))
                    w.Stop.Cancel();
    }

    public void Close(string? key = null)
    {
        lock (watch)
            foreach (var w in watchers)
                if (key is null || w.Key == key)
                    w.Stop.Cancel();
    }

    private async Task Accept(TcpListener door)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient guest;
            try
            {
                guest = await door.AcceptTcpClientAsync(stop.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                continue;
            }

            if (guest.Client.RemoteEndPoint is not IPEndPoint { Address: var from } || !IsNear(from) || !room.Wait(0))
            {
                guest.Dispose();
                continue;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    using (guest)
                        await Serve(guest.GetStream(), from);
                }
                catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
                {
                    // Gone before the end.
                }
                catch (Exception e)
                {
                    fail(e);
                }
                finally
                {
                    room.Release();
                }
            });
        }
    }

    // This PC, or one at home. Nothing from the internet, even if a router lets it in.
    public static bool IsNear(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6)
            a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a))
            return true;
        if (a.AddressFamily != AddressFamily.InterNetwork)
            return false;
        var b = a.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }

    // A site can point its own name at this PC to get around what keeps sites apart. So only by number, or this PC's own name.
    public static bool IsOwnHost(string host)
    {
        var name = host.LastIndexOf(':') is > 0 and var colon ? host[..colon] : host;
        return IPAddress.TryParse(name, out var a)
            ? IsNear(a)
            : name.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)
                || name.Equals(Environment.MachineName + ".local", StringComparison.OrdinalIgnoreCase);
    }

    private async Task Serve(NetworkStream s, IPAddress from)
    {
        Reply reply;
        using (var patience = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
        {
            patience.CancelAfter(Patience);
            var (head, body, problem) = await Read(s, patience.Token);
            if (head is null)
                reply = Says(problem, "Bad request");
            else if (!IsOwnHost(head.Headers.GetValueOrDefault("host", "")))
                reply = Says(403, "Open it by its address");
            else if (head.Method == "GET" && Files.TryGetValue(head.Path, out var file))
                reply = new Reply(200, file.Type, file.Body);
            else if (!head.Path.StartsWith("/api/", StringComparison.Ordinal))
                reply = Says(404, "Not here");
            else if (head.Method is not ("GET" or "POST"))
                reply = Says(405, "Not like that");
            // Only from the page itself, never from another site that is open in the same browser.
            else if (head.Method == "POST" && head.Headers.GetValueOrDefault("origin") != "http://" + head.Headers["host"])
                reply = Says(403, "Not from this page");
            else if (head is { Method: "POST", Path: "/api/in" })
                reply = Enter(from, body);
            else if (KeyOf(head) is not { } key || !gate.Knows(key))
                reply = Says(401, "Passcode needed");
            else if (head is { Method: "POST", Path: "/api/out" })
            {
                gate.Leave(key);
                Close(Gate.Name(key));
                reply = Json("{}") with { Cookie = $"{CookieName}=; HttpOnly; SameSite=Strict; Path=/; Max-Age=0" };
            }
            else if (head is { Method: "GET", Path: "/api/events" })
            {
                await Watch(s, Gate.Name(key));
                return;
            }
            else
                reply = await answer(new Request(head.Method, head.Path, head.Query, body));
        }

        using var last = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        last.CancelAfter(reply.File.Length > 0 ? Patience * 12 : Patience);
        await Write(s, reply, last.Token);
    }

    private Reply Enter(IPAddress from, byte[] body)
    {
        var given = "";
        try
        {
            using var json = JsonDocument.Parse(body);
            given = json.RootElement.GetProperty("code").GetString() ?? "";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return Says(400, "Bad request");
        }

        var (key, wait) = gate.Enter(from, given);
        if (key is not null)
            return Json("{}") with { Cookie = $"{CookieName}={key}; HttpOnly; SameSite=Strict; Path=/; Max-Age={30 * 24 * 3600}" };
        return wait > TimeSpan.Zero
            ? Says(429, $"Too many tries. Wait {Math.Ceiling(wait.TotalMinutes):0} min")
            : Says(403, "That's not the passcode");
    }

    private static string? KeyOf(Head h) =>
        h
            .Headers.GetValueOrDefault("cookie", "")
            .Split(';', StringSplitOptions.TrimEntries)
            .FirstOrDefault(c => c.StartsWith(CookieName + "=", StringComparison.Ordinal))
            ?[(CookieName.Length + 1)..];

    private async Task Watch(NetworkStream s, string key)
    {
        using var own = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        var w = new Watcher(
            key,
            Channel.CreateBounded<string>(new BoundedChannelOptions(MostWaiting) { FullMode = BoundedChannelFullMode.Wait }),
            own
        );
        lock (watch)
            watchers.Add(w);
        try
        {
            await s.WriteAsync(
                Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\n" + Fresh + Always + "\r\nretry: 2000\n\n"),
                own.Token
            );
            while (true)
            {
                var some = w.Waiting.Reader.WaitToReadAsync(own.Token).AsTask();
                while (await Task.WhenAny(some, Task.Delay(Pulse, own.Token)) != some)
                {
                    own.Token.ThrowIfCancellationRequested();
                    // Finds out whether the page is still there.
                    await s.WriteAsync(":\n\n"u8.ToArray(), own.Token);
                }

                if (!await some)
                    return;
                while (w.Waiting.Reader.TryRead(out var text))
                    await s.WriteAsync(Encoding.UTF8.GetBytes(text), own.Token);
            }
        }
        finally
        {
            lock (watch)
                watchers.Remove(w);
        }
    }

    private const string Fresh = "Cache-Control: no-store\r\n",
        Kept = "Cache-Control: private, max-age=604800\r\n";

    private const string Always =
        "Connection: close\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\n"
        + "Referrer-Policy: no-referrer\r\nCross-Origin-Resource-Policy: same-origin\r\n"
        + "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; font-src 'self'; img-src 'self' data:; manifest-src 'self'; worker-src 'self'; "
        + "base-uri 'none'; form-action 'none'; frame-ancestors 'none'\r\n";

    private static async Task Write(NetworkStream s, Reply r, CancellationToken stop)
    {
        await using var file =
            r.File.Length > 0 ? new FileStream(r.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, true) : null;
        var head =
            $"HTTP/1.1 {r.Status} {(HttpStatusCode)r.Status}\r\nContent-Type: {r.Type}\r\nContent-Length: {file?.Length ?? r.Body.Length}\r\n"
            + (r.Keep ? Kept : Fresh)
            + Always
            + (r.Cookie.Length > 0 ? $"Set-Cookie: {r.Cookie}\r\n" : "")
            + "\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(head), stop);
        if (file is not null)
            await file.CopyToAsync(s, 1 << 16, stop);
        else
            // In one go, browsers now and then wait forever for the end of a long one.
            for (var i = 0; i < r.Body.Length; i += Piece)
                await s.WriteAsync(r.Body.AsMemory(i, Math.Min(Piece, r.Body.Length - i)), stop);
        s.Socket.Shutdown(SocketShutdown.Send);
        // Closing with something unread would cut off the answer.
        var rest = new byte[1024];
        for (var i = 0; i < 64 && await s.ReadAsync(rest, stop) > 0; i++) { }
    }

    private static async Task<(Head? Head, byte[] Body, int Problem)> Read(NetworkStream s, CancellationToken stop)
    {
        var got = new byte[MostHead];
        var (n, end) = (0, -1);
        while (end < 0)
        {
            if (n == got.Length)
                return (null, [], 431);
            var more = await s.ReadAsync(got.AsMemory(n), stop);
            if (more == 0)
                throw new IOException("Closed");
            n += more;
            end = got.AsSpan(0, n).IndexOf("\r\n\r\n"u8);
        }

        if (Parse(Encoding.Latin1.GetString(got, 0, end)) is not { } head || head.Headers.ContainsKey("transfer-encoding"))
            return (null, [], 400);
        var length = 0;
        if (head.Headers.TryGetValue("content-length", out var said) && (!int.TryParse(said, out length) || length < 0))
            return (null, [], 400);
        if (length > MostBody)
            return (null, [], 413);
        var body = new byte[length];
        var here = Math.Min(length, n - end - 4);
        got.AsSpan(end + 4, here).CopyTo(body);
        await s.ReadExactlyAsync(body.AsMemory(here), stop);
        return (head, body, 0);
    }

    private static Head? Parse(string text)
    {
        var lines = text.Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length != 3 || !first[1].StartsWith('/') || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
            return null;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            // Twice the same one is only asked for by someone looking for a way in.
            if (colon < 1 || line[..colon].Any(char.IsWhiteSpace) || !headers.TryAdd(line[..colon], line[(colon + 1)..].Trim()))
                return null;
        }

        var mark = first[1].IndexOf('?');
        var query = new Dictionary<string, string>();
        if (mark >= 0)
            foreach (var pair in first[1][(mark + 1)..].Split('&'))
            {
                var parts = pair.Split('=', 2);
                query[Uri.UnescapeDataString(parts[0])] = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "";
            }

        return new Head(first[0], mark >= 0 ? first[1][..mark] : first[1], query, headers);
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Dispose();
        beside?.Dispose();
    }
}
