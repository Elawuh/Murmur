using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed partial class WindowTests
{
    private T Wait<T>(Task<T> task)
    {
        for (var i = 0; i < 2000 && !task.IsCompleted; i++)
        {
            Frames(1);
            Thread.Sleep(1);
        }

        return task.Result;
    }

    private static int FreePort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    private void SayALot()
    {
        plugin.Store.Clear();
        Say(XivChatType.Say, "Juno Farrow", "Has anyone seen Tam? They said they'd be at the fountain :smile:");
        Say(XivChatType.Say, "Sela Marsh", "Just left for the market board, back in a minute");
        Say(XivChatType.Say, "Wren Halloway", "I'll wait here then");
        Say(XivChatType.CustomEmote, "Hale Winter", "sits down on the edge of the fountain.");
        Say(XivChatType.Yell, "Miri Ashdown", "Treasure maps tonight at nine, everyone welcome!");
        Say(XivChatType.Party, "Corin Bly", "ready when you are https://example.com/guide?boss=3.");
        Say(XivChatType.Party, "Wren Halloway", "one more pull, then food");
        Say(XivChatType.FreeCompany, "Hazel Frost", "Workshop is done, new airship parts are in the chest");
        Say(XivChatType.Ls1, "Nell Ashby", "שלום לכולם! מישהו רוצה לבוא?");
        Say(XivChatType.TellIncoming, "Juno Farrow", "are you free later?");
        Say(XivChatType.TellOutgoing, "Juno Farrow", "yes, at nine <script>alert(1)</script>");
        Say(XivChatType.TellIncoming, "Odile Pemberton", "did you get the letter?");
        Say(XivChatType.SystemMessage, "", "You have entered a sanctuary.");
        Say(XivChatType.Echo, "", "[Murmur] Nothing new.");
    }

    private void TestWebPage()
    {
        var c = plugin.Config;
        Ok("web: off at first", c is { Web: false, WebAtHome: false } && !plugin.Web.Running);
        c.WebPort = FreePort();
        c.Web = true;
        Frames(2);
        Ok("web: on, with a passcode", plugin.Web is { Running: true, Problem: "" } && c.WebCode.Length == 9, plugin.Web.Problem);
        var host = $"http://localhost:{c.WebPort}";
        using var http = new HttpClient { BaseAddress = new Uri(host), Timeout = TimeSpan.FromSeconds(20) };
        JsonElement Get(string path) => JsonDocument.Parse(Wait(Task.Run(() => http.GetStringAsync(path)))).RootElement;
        JsonElement Post(string path, object what, bool own = true)
        {
            var m = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(JsonSerializer.Serialize(what)) };
            if (own)
                m.Headers.Add("Origin", host);
            return JsonDocument.Parse(Wait(Task.Run(() => http.SendAsync(m).Result.Content.ReadAsStringAsync()))).RootElement;
        }

        string Error(JsonElement e) => e.TryGetProperty("error", out var said) ? said.GetString()! : "";
        SayALot();
        Ok("web: locked", Error(Post("/api/send", new { to = "say", text = "hi" })) == "Passcode needed");
        Ok("web: in", Error(Post("/api/in", new { code = c.WebCode })) == "");
        var state = Get("/api/state");
        var chats = state.GetProperty("chats").EnumerateArray().Select(x => x.GetProperty("id").GetString()!).ToList();
        Ok(
            "web: every chat is there",
            new[] { "home", "near", "party", "fc", "ls1", "nn", "pvp", "mentions", "alerts", "log", "battle" }.All(chats.Contains)
                && chats.Count(Convs.IsTell) == 2,
            string.Join(" ", chats)
        );
        var ways = state.GetProperty("ways").EnumerateArray().Select(x => x.GetProperty("id").GetString()!).ToList();
        Ok(
            "web: and every channel to write in",
            new[] { "say", "yell", "shout", "party", "alliance", "fc", "ls1", "nn", "pvp" }.All(ways.Contains),
            string.Join(" ", ways)
        );
        List<string> Said(string chat) =>
            [
                .. Get("/api/messages?chat=" + Uri.EscapeDataString(chat))
                    .GetProperty("messages")
                    .EnumerateArray()
                    .Select(m => m.GetProperty("text").GetString()!),
            ];
        var near = Said("near");
        Ok(
            "web: what was said",
            near.Count == 5 && near[0].EndsWith("😄") && near[3] == "Hale Winter sits down on the edge of the fountain.",
            string.Join("|", near)
        );
        Ok("web: a chat that isn't there", Said("tell:No Body@Nowhere").Count == 0 && Said("side:zone").Count == 0);

        var tell = Convs.Tell("Juno Farrow", plugin.HomeWorld);
        plugin.Window.Open(Convs.Home);
        Say(XivChatType.TellIncoming, "Juno Farrow", "hello?");
        Frames(2);
        Ok("web: unread first", plugin.Store.Unread(tell) > 0, plugin.Store.Unread(tell));
        Post("/api/read", new { chat = tell });
        Ok("web: read in the browser is read", plugin.Store.Unread(tell) == 0);

        var before = sent.Count;
        void SentAt(int seconds) =>
            typeof(Murmur.Game.Outbox).GetProperty("LastSent")!.SetValue(plugin.Outbox, DateTime.Now.AddSeconds(seconds));
        JsonElement Send(string to, string text, int parts = 0)
        {
            SentAt(-5);
            var r = Post(
                "/api/send",
                new
                {
                    to,
                    text,
                    sent = parts,
                }
            );
            Frames(3);
            return r;
        }

        Ok("web: sends", Error(Send("party", "on my way 😄")) == "" && raw == "/party on my way :smile:", raw);
        Ok("web: to a person", Error(Send(tell, "hi there")) == "" && raw == $"/tell Juno Farrow@{plugin.HomeWorld} hi there", raw);
        Ok(
            "web: a typed channel",
            Send("say", "/fc evening all").GetProperty("to").GetString() == "fc" && raw == "/freecompany evening all",
            raw
        );
        Ok("web: an emote", Error(Send("party", "/em waves.")) == "" && raw == "/em waves.", raw);
        Ok("web: only once", sent.Count == before + 4, sent.Count - before);
        before = sent.Count;
        SentAt(5);
        Ok("web: too soon after another", Error(Post("/api/send", new { to = "say", text = "again" })) == "Wait a second");
        foreach (
            var bad in new[]
            {
                "/logout",
                " /logout",
                "\n/logout",
                "\u0001/logout",
                "/p /logout",
                "/party  /logout",
                "/murmur config",
                "/emotelist",
                "/e hello",
                "/wave",
                "/",
                "//logout",
            }
        )
            Ok("web: no commands: " + bad.Trim(), Error(Send("say", bad)).StartsWith("Only channels"), raw);
        foreach (
            var to in new[] { "", "ls7", "battle", "tell:A@B", "tell:Juno Farrow@X /logout", "tell:Juno\nFarrow Marsh@Omega", "side:zone" }
        )
            Ok("web: nowhere else: " + to.ReplaceLineEndings(" "), Error(Send(to, "hello")) == "Pick a channel first");
        Send("say", "one\n/logout");
        Ok("web: lines become one", raw == "/say one /logout", raw);
        sent.RemoveAt(sent.Count - 1);
        Ok("web: nothing of that was sent", sent.Count == before, sent.Count - before);
        var wordy = string.Join(" ", Enumerable.Repeat("word", 150));
        var first = Send("say", wordy);
        Ok(
            "web: long ones in parts",
            raw.EndsWith("(1/2)") && first.GetProperty("rest").GetString()!.StartsWith("word") && first.GetProperty("sent").GetInt32() == 1,
            raw
        );
        var second = Send("say", first.GetProperty("rest").GetString()!, 1);
        Ok("web: until all of it is sent", raw.EndsWith("(2/2)") && second.GetProperty("rest").GetString() == "", raw);
        c.WebSends = false;
        Ok("web: reading only", Error(Send("say", "hi")).StartsWith("Sending is off"));
        c.WebSends = true;

        // As it happens.
        var events = Wait(Task.Run(() => http.GetStreamAsync("/api/events")));
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var reading = Task.Run(() =>
        {
            using var r = new StreamReader(events);
            while (r.ReadLine() is { } line)
                lines.Enqueue(line);
        });
        bool Came(Func<string, bool> what)
        {
            for (var i = 0; i < 1500 && !lines.Any(what); i++)
            {
                Frames(1);
                Thread.Sleep(1);
            }
            return lines.Any(what);
        }
        Came(_ => plugin.Web.Pages > 0);
        Say(XivChatType.Party, "Corin Bly", "pulling");
        Ok("web: comes by itself", Came(l => l.Contains("\"pulling\"") && l.Contains("\"in\":[\"home\"") && l.Contains("\"party\"")));
        plugin.Mute("Corin Bly", plugin.HomeWorld, null);
        Say(XivChatType.Party, "Corin Bly", "muted words");
        Say(XivChatType.Party, "Tam Reed", "heard words");
        Ok(
            "web: nothing from someone muted",
            Came(l => l.Contains("heard words")) && !lines.Any(l => l.Contains("muted words")) && !Said("party").Contains("muted words")
        );
        plugin.Unmute("Corin Bly", plugin.HomeWorld);

        SettingsPage("Integrations", true);
        ImGui.SetWindowPos("Murmur settings###MurmurSettings", new Vector2(10, 10));
        Frames(4);
        var letters = Paint.Letters();
        Ok(
            "web: the passcode isn't on screen",
            letters.Contains("Passcode") && !letters.Contains(c.WebCode) && !letters.Contains(c.WebCode.Replace("-", ""))
        );
        Shot("95-web-settings");
        plugin.Settings.IsOpen = false;

        plugin.Web.NewCode();
        for (var i = 0; i < 1500 && !reading.IsCompleted; i++)
        {
            Frames(1);
            Thread.Sleep(1);
        }
        Ok(
            "web: a new passcode signs everyone out",
            reading.IsCompleted && Error(Post("/api/read", new { chat = "home" })) == "Passcode needed"
        );
        c.Web = false;
        Frames(2);
        var closed = false;
        try
        {
            using var none = new TcpClient("127.0.0.1", c.WebPort);
        }
        catch (SocketException)
        {
            closed = true;
        }
        Ok("web: off is off", closed && !plugin.Web.Running);

        using (var other = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true })
        {
            other.Start();
            c.WebPort = ((IPEndPoint)other.LocalEndpoint).Port;
            c.Web = true;
            Frames(3);
            Ok("web: says when the port is taken", plugin.Web is { Running: false, Problem.Length: > 0 }, plugin.Web.Problem);
            c.Web = false;
            Frames(2);
        }
        plugin.Store.Clear();
        plugin.Window.Open(Convs.Home);
        Frames(2);
    }

    // To look at in a browser: runs for the minutes in MURMUR_WEB, with someone talking now and then.
    private void ShowWebPage()
    {
        var c = plugin.Config;
        (c.WebPort, c.WebCode, c.Web) = (27271, "test-test", true);
        SayALot();
        var end = DateTime.Now.AddMinutes(double.Parse(Environment.GetEnvironmentVariable("MURMUR_WEB") ?? "5"));
        var (next, n) = (DateTime.Now.AddSeconds(20), 0);
        plugin.Outbox.Submit = b =>
        {
            var said = Encoding.UTF8.GetString(b).Split(' ', 2);
            var type = said[0] switch
            {
                "/party" => XivChatType.Party,
                "/freecompany" => XivChatType.FreeCompany,
                "/yell" => XivChatType.Yell,
                _ => XivChatType.Say,
            };
            Say(type, "Wren Halloway", said[1]);
        };
        while (DateTime.Now < end)
        {
            Frames(1);
            Thread.Sleep(30);
            if (DateTime.Now < next)
                continue;
            next = DateTime.Now.AddSeconds(15);
            Say(++n % 2 == 0 ? XivChatType.Party : XivChatType.Say, "Tam Reed", $"still here ({n})");
        }
        c.Web = false;
        Frames(2);
    }
}
