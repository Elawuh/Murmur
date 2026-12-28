using System.Net;
using System.Net.Sockets;
using System.Text;
using Murmur.Web;

internal static class WebTests
{
    public static void Run(Action<string, bool, object?> ok)
    {
        var now = new DateTime(2026, 3, 1);
        var gate = new Gate(() => now);
        IPAddress a = IPAddress.Parse("192.168.1.5"),
            b = IPAddress.Parse("192.168.1.6");
        ok("web: nobody gets in without a passcode", gate.Enter(a, "").Key is null, null);
        gate.Use("abcd-efgh", new Dictionary<string, DateTime>());
        var key = gate.Enter(a, " ABCDEFGH ").Key;
        ok("web: in with the passcode", key is { Length: 64 } && gate.Knows(key), key);
        ok("web: the key itself isn't kept", !gate.Known().ContainsKey(key!), null);
        ok("web: not with another key", !gate.Knows("") && !gate.Knows(new string('0', 64)), null);
        for (var i = 0; i < Gate.Tries; i++)
            gate.Enter(b, "wrong" + i);
        ok("web: locked after a few wrong ones", gate.Enter(b, "abcd-efgh") is { Key: null, Wait.TotalMinutes: > 9 }, null);
        ok("web: others can still get in", gate.Enter(a, "abcd-efgh").Key is not null, null);
        now = now.AddMinutes(11);
        ok("web: and later again", gate.Enter(b, "abcd-efgh").Key is not null, null);
        for (var i = 0; i < Gate.TriesOfAll; i++)
            gate.Enter(IPAddress.Parse("10.0.0." + i), "wrong");
        ok("web: many at once lock it for all", gate.Enter(a, "abcd-efgh").Key is null && gate.Knows(key!), null);
        var kept = gate.Known();
        gate.Use("abcd-efgh", kept);
        ok("web: known after a restart", gate.Knows(key!), null);
        now = now.AddDays(31);
        ok("web: not after a month", !gate.Knows(key!), null);
        ok("web: passcodes differ", Enumerable.Range(0, 200).Select(_ => Gate.NewCode()).Distinct().Count() == 200, Gate.NewCode());

        ok(
            "web: only from home",
            new[] { "127.0.0.1", "10.2.3.4", "172.16.0.1", "172.31.9.9", "192.168.0.7", "::ffff:192.168.0.7", "::1" }.All(s =>
                WebServer.IsNear(IPAddress.Parse(s))
            )
                && !new[]
                {
                    "8.8.8.8",
                    "172.32.0.1",
                    "172.15.0.1",
                    "192.169.0.1",
                    "100.64.0.1",
                    "::ffff:8.8.8.8",
                    "2a00::1",
                    "0.0.0.0",
                }.Any(s => WebServer.IsNear(IPAddress.Parse(s))),
            null
        );
        ok(
            "web: only by its own address",
            new[] { "localhost:27270", "LOCALHOST", "192.168.1.2:27270", "127.0.0.1", Environment.MachineName + ":1" }.All(
                WebServer.IsOwnHost
            )
                && !new[] { "", "evil.example", "evil.example:27270", "localhost.evil.example", "8.8.8.8", "192.168.1.2.evil.example" }.Any(
                    WebServer.IsOwnHost
                ),
            null
        );

        gate = new Gate(() => now);
        gate.Use("abcd-efgh", new Dictionary<string, DateTime>());
        var asked = new List<string>();
        var broken = new List<Exception>();
        using var server = new WebServer(
            0,
            true,
            gate,
            r =>
            {
                lock (asked)
                    asked.Add($"{r.Method} {r.Path} {r.Query.GetValueOrDefault("chat")} {Encoding.UTF8.GetString(r.Body)}");
                return Task.FromResult(WebServer.Json("{\"fine\":true}"));
            },
            broken.Add
        );
        var host = "localhost:" + server.Port;

        string Raw(string text, int parts = 1)
        {
            using var c = new TcpClient();
            c.Connect(IPAddress.Loopback, server.Port);
            c.ReceiveTimeout = 5000;
            var s = c.GetStream();
            var bytes = Encoding.UTF8.GetBytes(text);
            foreach (var part in bytes.Chunk(Math.Max(1, (bytes.Length + parts - 1) / parts)))
            {
                s.Write(part);
                s.Flush();
                if (parts > 1)
                    Thread.Sleep(3);
            }
            try
            {
                using var r = new StreamReader(s);
                return r.ReadToEnd();
            }
            catch (IOException)
            {
                return "cut off";
            }
        }

        string Get(string path, string headers = "", string? as_ = null) =>
            Raw($"GET {path} HTTP/1.1\r\nHost: {as_ ?? host}\r\n{headers}\r\n");
        string Post(string path, string body, string headers) =>
            Raw($"POST {path} HTTP/1.1\r\nHost: {host}\r\n{headers}Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}");
        string From(string origin) => $"Origin: {origin}\r\n";
        bool Is(string reply, int status) => reply.StartsWith($"HTTP/1.1 {status} ");
        var own = From("http://" + host);

        var page = Get("/");
        ok(
            "web: the page",
            Is(page, 200) && page.Contains("<title>Murmur</title>") && page.Contains("default-src 'none'"),
            page[..Math.Min(80, page.Length)]
        );
        ok("web: with its style and script", Is(Get("/page.css"), 200) && Is(Get("/page.js"), 200), null);
        var app = Get("/page.json");
        ok(
            "web: can be saved as an app",
            Is(app, 200) && app.Contains("application/manifest+json") && app.Contains("standalone") && page.Contains("/page.json"),
            app[..Math.Min(80, app.Length)]
        );
        ok(
            "web: every icon it names is there",
            System.Text.RegularExpressions.Regex.Matches(app, "\"src\": \"(.+?)\"") is { Count: 3 } icons
                && icons.All(i => Is(Get(i.Groups[1].Value), 200) && Get(i.Groups[1].Value).Contains("image/png"))
                && Is(Get("/worker.js"), 200),
            null
        );
        ok(
            "web: nothing in it before the passcode",
            Is(Get("/api/state"), 401) && Is(Get("/api/events"), 401) && asked.Count == 0,
            asked.Count
        );
        ok("web: not for a made up key", Is(Get("/api/state", $"Cookie: murmur={new string('a', 64)}\r\n"), 401), null);
        ok("web: not under another name", Is(Get("/", "", "evil.example"), 403) && Is(Get("/api/state", "", "evil.example"), 403), null);
        ok(
            "web: other files aren't there",
            Is(Get("/../Murmur.json"), 404) && Is(Get("/%2e%2e/x"), 404) && Is(Get("/page.html"), 404),
            null
        );
        ok("web: a wrong passcode", Is(Post("/api/in", "{\"code\":\"nope\"}", own), 403), null);
        ok("web: not from another site", Is(Post("/api/in", "{\"code\":\"abcd-efgh\"}", From("http://evil.example")), 403), null);
        ok("web: nor without saying from where", Is(Post("/api/in", "{\"code\":\"abcd-efgh\"}", ""), 403) && gate.Count == 0, null);
        var into = Post("/api/in", "{\"code\":\"abcd-efgh\"}", own);
        ok("web: the right one", Is(into, 200) && into.Contains("HttpOnly; SameSite=Strict"), into);
        var cookie = "Cookie: x=1; murmur=" + into.Split("murmur=")[1][..64] + "\r\n";
        ok("web: then it answers", Get("/api/state", cookie).EndsWith("{\"fine\":true}"), null);
        ok(
            "web: in small pieces as well",
            Raw($"POST /api/send?chat=ls1 HTTP/1.1\r\nHost: {host}\r\n{own}{cookie}Content-Length: 9\r\n\r\nשלום!", 40).EndsWith("}")
                && asked[^1] == "POST /api/send ls1 שלום!",
            asked[^1]
        );
        ok("web: another site can't send with it", Is(Post("/api/send", "{}", From("http://evil.example") + cookie), 403), null);
        ok("web: odd ways to ask", Is(Raw($"PUT /api/state HTTP/1.1\r\nHost: {host}\r\n{cookie}\r\n"), 405), null);
        ok("web: nonsense", Is(Raw("hello\r\n\r\n"), 400) && Is(Raw("GET  HTTP/1.1\r\n\r\n"), 400), null);
        ok(
            "web: two lengths",
            Is(Raw($"POST /api/send HTTP/1.1\r\nHost: {host}\r\nContent-Length: 1\r\nContent-Length: 2\r\n\r\na"), 400),
            null
        );
        ok("web: in chunks", Is(Raw($"POST /api/send HTTP/1.1\r\nHost: {host}\r\nTransfer-Encoding: chunked\r\n\r\n0\r\n\r\n"), 400), null);
        ok("web: too long", Is(Raw($"POST /api/send HTTP/1.1\r\nHost: {host}\r\nContent-Length: 999999999\r\n\r\n"), 413), null);
        ok("web: a negative length", Is(Raw($"POST /api/send HTTP/1.1\r\nHost: {host}\r\nContent-Length: -5\r\n\r\n"), 400), null);
        ok("web: a head without end", Is(Raw("GET / HTTP/1.1\r\nHost: a\r\nX: " + new string('x', 16 * 1024)), 431), null);

        // What is said comes by itself.
        using (var c = new TcpClient())
        {
            c.Connect(IPAddress.Loopback, server.Port);
            c.ReceiveTimeout = 5000;
            c.GetStream().Write(Encoding.ASCII.GetBytes($"GET /api/events HTTP/1.1\r\nHost: {host}\r\n{cookie}\r\n"));
            for (var i = 0; i < 500 && server.Watching == 0; i++)
                Thread.Sleep(5);
            server.Push("said", "{\"n\":1}");
            var r = new StreamReader(c.GetStream());
            var got = "";
            while (!got.Contains("\"n\":1") && r.ReadLine() is { } line)
                got += line + "\n";
            ok("web: new messages come by themselves", got.Contains("event: said\ndata: {\"n\":1}"), got);
            ok(
                "web: signing out ends that",
                Is(Post("/api/out", "{}", own + cookie), 200) && r.ReadToEnd().Trim().Length == 0 && gate.Count == 0,
                null
            );
        }

        for (var i = 0; i < 500 && server.Watching > 0; i++)
            Thread.Sleep(5);
        ok("web: and forgets it", server.Watching == 0 && Is(Get("/api/state", cookie), 401), server.Watching);

        // Many at once, some of which never finish asking.
        var slow = Enumerable.Range(0, 20).Select(_ => new TcpClient("127.0.0.1", server.Port)).ToList();
        var fine = 0;
        Parallel.For(0, 60, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            if (Is(Get("/"), 200))
                Interlocked.Increment(ref fine);
        });
        ok("web: slow ones don't hold up others", fine == 60, fine);
        slow.ForEach(c => c.Dispose());
        ok("web: nothing broke", broken.Count == 0, broken.FirstOrDefault());
        var taken = false;
        try
        {
            using var second = new WebServer(server.Port, true, gate, _ => null!, broken.Add);
        }
        catch (SocketException)
        {
            taken = true;
        }

        ok("web: a port that is taken", taken, null);
    }
}
