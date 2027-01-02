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

    private void UseRealAssets()
    {
        var assets = Directory
            .GetDirectories(Path.Combine(hooks, @"..\..\..\dalamudAssets"))
            .First(d => Directory.Exists(Path.Combine(d, "UIRes")));
        ((Fake)(object)Murmur.Svc.Interface).On["get_DalamudAssetDirectory"] = _ => new DirectoryInfo(assets);
    }

    private void TestWebPage()
    {
        UseRealAssets();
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
        Ok(
            "web: tells by themselves",
            state
                .GetProperty("chats")
                .EnumerateArray()
                .All(x =>
                    Convs.IsTell(x.GetProperty("id").GetString()!) == (x.TryGetProperty("folder", out var at) && at.GetString() == "tells")
                )
        );
        List<string> In(string chat) =>
            Get("/api/messages?chat=" + Uri.EscapeDataString(chat))
                .GetProperty("messages")
                .EnumerateArray()
                .Select(x => x.GetProperty("chat").GetString()!)
                .Distinct()
                .ToList();
        var folder = TabFolders.Add(c.Folders, "Raid", Convs.Party);
        TabFolders.Put(c.Folders, folder, Convs.Company);
        plugin.Save();
        Ok(
            "web: a folder as a whole",
            In(folder.Key()).ToHashSet().SetEquals([Convs.Party, Convs.Company]),
            string.Join(" ", In(folder.Key()))
        );
        var tells = In("folder:tells");
        Ok("web: all tells as a whole", tells.Count > 1 && tells.All(Convs.IsTell), string.Join(" ", tells));
        Ok("web: a folder that isn't there", In("folder:77").Count == 0);
        plugin.Window.Open(Convs.Alerts);
        Say(XivChatType.Party, "Hale Winter", "in the folder");
        var unread = plugin.Store.Unread(Convs.Party);
        Post("/api/read", new { chat = folder.Key() });
        Ok("web: reading a folder reads what is in it", unread > 0 && plugin.Store.Unread(Convs.Party) == 0, unread);
        Say(XivChatType.Party, "Hale Winter", "merci");
        Say(XivChatType.Echo, "", $"[Babel] [Party] Hale Winter@{plugin.HomeWorld}: thank you");
        var last = Get("/api/messages?chat=party").GetProperty("messages").EnumerateArray().TakeLast(2).ToArray();
        Ok(
            "web: a translation belongs to what was said",
            last[1].GetProperty("of").GetInt32() == last[0].GetProperty("n").GetInt32()
                && last[1].GetProperty("who").GetString() == last[0].GetProperty("who").GetString()
                && last[1].GetProperty("body").ToString() is var words
                && words.Contains("thank you")
                && words.Contains("translated")
                && !words.Contains("Babel"),
            last[1]
        );
        c.Folders.Clear();
        plugin.Save();
        plugin.Window.Open(Convs.Home);
        var ways = state.GetProperty("ways").EnumerateArray().Select(x => x.GetProperty("id").GetString()!).ToList();
        Ok(
            "web: and every channel to write in",
            new[] { "say", "yell", "shout", "party", "alliance", "fc", "ls1", "nn", "pvp" }.All(ways.Contains),
            string.Join(" ", ways)
        );
        List<string> Said(string chat) =>
            [.. Get("/api/messages?chat=" + Uri.EscapeDataString(chat)).GetProperty("messages").EnumerateArray().Select(Words)];
        // An emoji as its file between colons.
        static string Words(JsonElement m) =>
            string.Concat(
                m.GetProperty("body")
                    .EnumerateArray()
                    .Select(r =>
                        r.TryGetProperty("emoji", out var e) ? $":{e.GetString()}:"
                        : r.TryGetProperty("text", out var t) ? t.GetString()
                        : ""
                    )
            );
        var near = Said("near");
        Ok(
            "web: what was said",
            near.Count == 5 && near[0].EndsWith(":1f604:") && near[3] == "sits down on the edge of the fountain.",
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
            typeof(Murmur.Game.Outbox).GetProperty("LastSent")!.SetValue(plugin.Outbox, DateTime.UtcNow.AddSeconds(seconds));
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
        Ok("web: one from the list of emotes", Error(Send("party", "/wave motion")) == "" && raw == "/wave motion", raw);
        Ok("web: only once", sent.Count == before + 5, sent.Count - before);
        before = sent.Count;
        SentAt(5);
        Ok("web: too soon after another", Error(Post("/api/send", new { to = "say", text = "again" })) == "Wait a second");
        foreach (
            var bad in new[]
            {
                "/logout",
                "\n/logout",
                "\u0001/logout",
                "/p /logout",
                "/party  /logout",
                "/murmur config",
                "/emotelist",
                "/e hello",
                "/wave /logout",
                "/wavee",
                "/",
                "//logout",
            }
        )
            Ok("web: no commands: " + bad.Trim(), Error(Send("say", bad)).StartsWith("Only channels"), raw);
        foreach (
            var to in new[] { "", "ls7", "battle", "tell:A@B", "tell:Juno Farrow@X /logout", "tell:Juno\nFarrow Marsh@Omega", "side:zone" }
        )
            Ok("web: nowhere else: " + to.ReplaceLineEndings(" "), Error(Send(to, "hello")) == "Pick a channel first");
        Send("say", " /logout");
        Ok("web: a space before it makes it text", raw == "/say /logout", raw);
        sent.RemoveAt(sent.Count - 1);
        var someone = plugin.Outbox.PlayerFor;
        plugin.Outbox.PlayerFor = s => s == "<t>" ? new Target(Chan.Tell, 0, "Juno Farrow", "Gilgamesh") : null;
        Send("say", "/tell <t> hi");
        Ok("web: a tell to the target", raw == "/tell Juno Farrow@Gilgamesh hi", raw);
        sent.RemoveAt(sent.Count - 1);
        plugin.Outbox.PlayerFor = someone;
        c.SpaceIsText = false;
        Ok("web: unless that is off", Error(Send("say", " /logout")).StartsWith("Only channels"), raw);
        c.SpaceIsText = true;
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
        Say(XivChatType.TellIncoming, "Corin Bly", "psst");
        Say(XivChatType.TellOutgoing, "Corin Bly", "yes?");
        Ok(
            "web: tells can notify, but not my own or just anything",
            Came(l => l.Contains("\"yes?\""))
                && lines.Any(l => l.Contains("\"psst\"") && l.Contains("\"alert\":true"))
                && !lines.Any(l => (l.Contains("\"yes?\"") || l.Contains("\"pulling\"")) && l.Contains("\"alert\""))
        );
        plugin.Mute("Corin Bly", plugin.HomeWorld, null);
        Say(XivChatType.Party, "Corin Bly", "muted words");
        Say(XivChatType.Party, "Tam Reed", "heard words");
        Ok(
            "web: nothing from someone muted",
            Came(l => l.Contains("heard words")) && !lines.Any(l => l.Contains("muted words")) && !Said("party").Contains("muted words")
        );
        plugin.Unmute("Corin Bly", plugin.HomeWorld);

        TestWebFinding(Get, (path, what) => Post(path, what), l => Came(l));
        TestWebLook(Get, http);

        SettingsPage("Browser", true);
        ImGui.GetIO().AddMousePosEvent(300, 300);
        ImGui.GetIO().AddMouseWheelEvent(0, -40);
        ImGui.SetWindowPos("Murmur settings###MurmurSettings", new Vector2(10, 10));
        Frames(4);
        var letters = Paint.Letters();
        Ok(
            "web: the passcode isn't on screen",
            letters.Contains("Passcode") && !letters.Contains(c.WebCode) && !letters.Contains(c.WebCode.Replace("-", ""))
        );
        Shot("95-web-settings");
        copied.Clear();
        var code = LineOf("Passcode");
        ClickOn(code.X + 169, code.Y + 9);
        Ok(
            "web: the passcode copied without showing it",
            copied.SequenceEqual([c.WebCode]),
            string.Join(" ", copied.Select(x => x.Length))
        );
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

    private void TestWebFinding(Func<string, JsonElement> get, Func<string, object, JsonElement> post, Func<Func<string, bool>, bool> came)
    {
        var (c, here) = (plugin.Config, plugin.HomeWorld);
        List<string> Offers(string head, bool asked = false) =>
            [
                .. post("/api/suggest", new { head, asked })
                    .GetProperty("items")
                    .EnumerateArray()
                    .Select(x => x.GetProperty("insert").GetString()!),
            ];
        var offers = Offers("/");
        Ok(
            "web: suggests channels",
            Offers("/par").Contains("/party ") && Offers("/te").Contains("/tell "),
            string.Join(" ", Offers("/par"))
        );
        Ok("web: and emotes", Offers("/wav").Contains("/wave "), string.Join(" ", Offers("/wav")));
        Ok(
            "web: but nothing it can't send",
            offers.Count > 0 && Offers("/logou").Count == 0 && Offers("/murm").Count == 0 && Offers("/ec").All(o => !o.StartsWith("/echo")),
            string.Join(" ", Offers("/ec"))
        );
        Ok("web: emoji", Offers("so nice :piz").Contains(":pizza: "), string.Join(" ", Offers("so nice :piz")));
        Ok("web: names", Offers("/tell Jun").Contains($"Juno Farrow@{here} "), string.Join(" ", Offers("/tell Jun")));
        Ok(
            "web: nothing unasked in the middle of a line",
            Offers("hello Jun").Count == 0 && Offers("hello Jun", true).Contains("Juno Farrow ")
        );
        Ok("web: nothing for a very long line", Offers(":" + new string('p', 600)).Count == 0);

        var has = Murmur.Game.GameActions.Unlocked;
        Murmur.Game.GameActions.Unlocked = e => e.Command != "/wave" && has(e);
        Ok("web: no emotes the character hasn't got", post("/api/send", new { to = "say", text = "/wave" }).TryGetProperty("error", out _));
        Murmur.Game.GameActions.Unlocked = has;

        var saves = c.SaveHistory;
        c.SaveHistory = true;
        for (var i = 0; i < 90; i++)
            Say(XivChatType.Party, "Rook Tanner", $"lantern number {i}");
        Say(XivChatType.Say, "Ivy Lockhart", "a lantern of my own");
        Frames(5);
        JsonElement Found(string words, string who = "", int skip = 0, bool rows = false) =>
            post(
                "/api/search",
                new
                {
                    words,
                    who,
                    skip,
                    rows,
                }
            );
        List<string> Texts(JsonElement r) =>
            [
                .. r.GetProperty("messages")
                    .EnumerateArray()
                    .Select(m =>
                        string.Concat(
                            m.GetProperty("body").EnumerateArray().Select(b => b.TryGetProperty("text", out var t) ? t.GetString() : "")
                        )
                    ),
            ];
        // Lines are written on the side, which takes longer on a busy PC.
        void Written(string text)
        {
            for (var until = DateTime.Now.AddSeconds(5); DateTime.Now < until && Texts(Found(text)).Count == 0; )
            {
                Frames(1);
                Thread.Sleep(20);
            }
        }
        Written("a lantern of my own");
        var first = Found("lantern number");
        var texts = Texts(first);
        Ok(
            "web: finds saved messages, the newest last",
            texts.Count == 80
                && texts[0] == "lantern number 10"
                && texts[^1] == "lantern number 89"
                && first.GetProperty("more").GetBoolean(),
            $"{texts.Count} {texts[0]} {texts[^1]}"
        );
        var rest = Texts(Found("lantern number", skip: 80));
        Ok("web: and those before", rest.Count == 10 && rest[0] == "lantern number 0" && rest[^1] == "lantern number 9", $"{rest.Count}");
        Say(XivChatType.Party, "Rook Tanner", "lantern number 90");
        Frames(5);
        Written("lantern number 90");
        Ok("web: the same again has what came since", Texts(Found("lantern number"))[^1] == "lantern number 90");
        var ivy = Texts(Found("", "Ivy Lockhart@" + here));
        Ok("web: by one person", ivy.Contains("a lantern of my own") && !ivy.Exists(t => t.Contains("number")), string.Join("|", ivy));
        plugin.Mute("Ivy Lockhart", here, null);
        Ok("web: not from someone muted", Texts(Found("a lantern of")).Count == 0);
        plugin.Unmute("Ivy Lockhart", here);
        Ok("web: nothing found", Texts(Found("xyzzyplugh")).Count == 0 && Found("xyzzyplugh").GetProperty("saves").GetBoolean());
        c.SaveHistory = saves;

        var (readNear, roster) = (plugin.Neighbours.Read, plugin.Roster);
        var (find, ready, askFor, readOne) = (roster.Find, roster.Ready, roster.Ask, roster.Read);
        plugin.Neighbours.Read = () => [new("Hale Winter", here, 3), new("Nell Ashby", "Kujata", 21, Murmur.Game.Presence.Away)];
        List<string> wanted = [];
        (roster.Find, roster.Ready) = (() => [Convs.Company, "ls1"], _ => true);
        roster.Ask = id =>
        {
            wanted.Add(id);
            return id != "ls1";
        };
        roster.Read = _ =>
            [
                new("Miri Ashdown", here, Murmur.Game.Presence.Online, "Old Gridania"),
                new("Tam Reed", here, Murmur.Game.Presence.Offline, ""),
                new("Nell Ashby", "", Murmur.Game.Presence.Offline, ""),
            ];
        roster.Clear();
        Wait(Task.Delay(1100).ContinueWith(_ => 0));
        var people = get("/api/people");
        var around = people.GetProperty("around").EnumerateArray().ToList();
        Ok(
            "web: who is around, nearest first",
            around.Count == 2
                && around[0].GetProperty("who").GetString() == "Hale Winter@" + here
                && around[0].GetProperty("far").GetString() == "3 y"
                && !around[0].TryGetProperty("world", out _)
                && around[1].GetProperty("world").GetString() == "Kujata",
            people
        );
        Ok(
            "web: and who of them is away",
            !around[0].TryGetProperty("doing", out _)
                && around[1].GetProperty("doing")[0].GetProperty("name").GetString() == "Away"
                && around[1].GetProperty("doing")[0].GetProperty("id").GetInt32() == 17,
            people
        );
        var readFriends = plugin.People.ReadFriends;
        plugin.People.ReadFriends = () => [("Nell Ashby", "Kujata")];
        string Listed(bool chat, bool lists)
        {
            (c.FriendIcon, c.ListFriend) = (chat, lists);
            plugin.People.Clear();
            plugin.People.Refresh();
            var top = get("/api/people").GetProperty("around")[0];
            return top.GetProperty("who").GetString()!.Split('@')[0] + (top.TryGetProperty("marks", out var marks) ? " " + marks : "");
        }
        Ok("web: icons in lists go by what is ticked for lists", Listed(false, true) == "Nell Ashby [\"friend\"]", Listed(false, true));
        Ok("web: friends are also first without the icon", Listed(true, false) == "Nell Ashby", Listed(true, false));
        (plugin.People.ReadFriends, c.FriendIcon, c.ListFriend) = (readFriends, true, true);
        plugin.People.Clear();
        List<JsonElement> Groups(JsonElement from) => from.GetProperty("groups").EnumerateArray().ToList();
        Ok(
            "web: nobody is listed while it's folded",
            Groups(people).Count == 3 && !Groups(people)[0].TryGetProperty("people", out _),
            people
        );
        roster.Clear();
        wanted.Clear();
        people = get("/api/people?open=friends,ls1&ask=1");
        Ok("web: and that it's being asked for", Groups(people)[0].GetProperty("busy").GetBoolean(), people);
        Ok("web: one that is open says it's looking", Groups(people)[0].GetProperty("note").GetString() == "Looking…", people);
        for (
            var until = DateTime.Now.AddSeconds(7);
            DateTime.Now < until && new[] { "friends", "ls1", "fc" }.Any(roster.Waits);
            Thread.Sleep(20)
        )
            Frames(1);
        people = get("/api/people?open=friends,ls1");
        var friends = Groups(people)[0];
        Ok(
            "web: then which friends are online and where",
            friends.GetProperty("people").EnumerateArray().Select(f => f.GetProperty("name").GetString()).ToList() is ["Miri Ashdown"]
                && friends.GetProperty("people")[0].GetProperty("place").GetString() == "Old Gridania",
            people
        );
        Ok("web: and nothing is asked for any more", !friends.TryGetProperty("busy", out _), people);
        var everyone = Groups(get("/api/people?open=friends&offline=1"))[0];
        Ok(
            "web: those who are offline too, when wanted",
            everyone.GetProperty("people").EnumerateArray().Select(f => f.GetProperty("online").GetString()).ToList()
                is ["online", "offline", "offline"]
                && everyone.GetProperty("count").GetString() == "1",
            everyone.ToString()
        );
        Ok("web: or that it can't be told", Groups(people)[2].GetProperty("note").GetString() == "Unable to retrieve", people);
        Ok(
            "web: what is folded only has its number",
            Groups(people)[1].GetProperty("count").GetString() == "1" && !Groups(people)[1].TryGetProperty("people", out _),
            people
        );
        Ok("web: each was asked for once", wanted.Order().ToList() is ["fc", "friends", "ls1"], string.Join(",", wanted));
        plugin.Neighbours.Read = readNear;
        (roster.Find, roster.Ready, roster.Ask, roster.Read) = (find, ready, askFor, readOne);
        roster.Clear();

        var rowed = get("/api/messages?chat=party&rows=1").GetProperty("messages").EnumerateArray().Last();
        var blocked = get("/api/messages?chat=party&rows=0").GetProperty("messages").EnumerateArray().Last();
        Ok("web: a page can have rows of its own", rowed.TryGetProperty("flat", out _) && !blocked.TryGetProperty("flat", out _), rowed);
        Say(XivChatType.Party, "Rook Tanner", "both ways");
        Ok("web: new ones come for both", came(l => l.Contains("both ways") && l.Contains("\"other\":{") && l.Contains("\"flat\":true")));
        Ok("web: and the game keeps its own", c.Layout == Murmur.Layout.Blocks);
    }

    private void TestWebLook(Func<string, JsonElement> get, HttpClient http)
    {
        var c = plugin.Config;
        JsonElement State() => get("/api/state");
        // By folder, or "more".
        List<string> Ids(string? place) =>
            [
                .. State()
                    .GetProperty("chats")
                    .EnumerateArray()
                    .Where(x =>
                        (
                            x.TryGetProperty("folder", out var at) ? at.GetString()
                            : x.TryGetProperty("more", out _) ? "more"
                            : null
                        ) == place
                    )
                    .Select(x => x.GetProperty("id").GetString()!),
            ];

        var game = plugin.Window.Ordered().Where(x => !Convs.IsTell(x)).ToList();
        Ok("web: the tabs of the game, in its order", Ids(null).SequenceEqual(game), string.Join(" ", Ids(null)));
        c.HiddenTabs.Add(Convs.Log);
        Ok(
            "web: hidden ones are under more",
            !Ids(null).Contains(Convs.Log) && Ids("more").Contains(Convs.Log),
            string.Join(" ", Ids("more"))
        );
        c.HiddenTabs.Remove(Convs.Log);

        var tell = Convs.Tell("Juno Farrow", plugin.HomeWorld);
        var folder = TabFolders.Add(c.Folders, "Raid", Convs.Party);
        TabFolders.Put(c.Folders, folder, tell);
        (folder.Icon, folder.Colour, folder.Folded) = (0xf6e2, 0xFF3366CC, true);
        var state = State();
        var sent = state.GetProperty("folders")[0];
        Ok(
            "web: folders, with their icon and colour",
            sent.GetProperty("name").GetString() == "Raid"
                && sent.GetProperty("icon").GetString() == "\uf6e2"
                && sent.GetProperty("ink").GetString() == "#cc6633"
                && sent.GetProperty("closed").GetBoolean(),
            sent
        );
        var inside = state
            .GetProperty("chats")
            .EnumerateArray()
            .Where(x => x.TryGetProperty("folder", out var f) && f.GetString() == folder.Id)
            .Select(x => x.GetProperty("id").GetString()!);
        Ok("web: and what's in them", inside.SequenceEqual([Convs.Party, tell]) && !Ids("tells").Contains(tell), string.Join(" ", inside));
        c.Folders.Clear();

        c.HiddenTabs.Add(Murmur.Core.Sources.Tells);
        Ok("web: no tells folder with tells in Home", Ids("tells").Count == 0 && !Ids("more").Exists(Convs.IsTell));
        c.HiddenTabs.Remove(Murmur.Core.Sources.Tells);

        JsonElement Last(string chat) =>
            get("/api/messages?chat=" + Uri.EscapeDataString(chat)).GetProperty("messages").EnumerateArray().Last();
        c.PeopleLooks["Sela Marsh@" + plugin.HomeWorld] = new NameLook
        {
            Gradient = true,
            Glow = true,
            To = 0xFF00FF00,
        };
        plugin.Restyle();
        Say(XivChatType.Party, "Sela Marsh", "(( back soon )) :heart: <3 https://example.com/a?b=1&c=<b>");
        var m = Last("party");
        var body = m.GetProperty("body").EnumerateArray().ToList();
        Ok(
            "web: a gradient and glow",
            m.GetProperty("paint") is var paint
                && paint.GetProperty("glowTo").GetString() == "#00ff00"
                && paint.TryGetProperty("glow", out _),
            m
        );
        Ok(
            "web: roleplay colours",
            body[0].GetProperty("text").GetString() == "(( back soon ))"
                && body[0].GetProperty("ink").GetString() == WebInk(plugin.Theme.Ooc),
            m
        );
        Ok("web: a link", body.Exists(r => r.TryGetProperty("url", out var u) && u.GetString() == "https://example.com/a?b=1&c="), m);
        Ok("web: the name once, not in the text", m.GetProperty("head").EnumerateArray().Any(r => r.TryGetProperty("named", out _)), m);
        Say(XivChatType.Party, "Wren Halloway", "mine");
        m = Last("party");
        Ok(
            "web: my own on the right",
            m.GetProperty("right").GetBoolean()
                && !m.TryGetProperty("head", out _)
                && m.GetProperty("back").GetString() == WebInk(plugin.Theme.Colour(Convs.Party)),
            m
        );
        c.Layout = Murmur.Layout.Rows;
        m = Last("party");
        Ok("web: rows", m.GetProperty("flat").GetBoolean() && m.TryGetProperty("head", out _), m);
        c.Layout = Murmur.Layout.Blocks;
        (c.HideNames, Names.Mask.On) = (true, true);
        Ok("web: names hidden in the game", Last("party").ToString().Contains("mine") && Ids("tells").Contains(tell) && Names.Mask.On);
        (c.HideNames, Names.Mask.On) = (false, false);
        c.PeopleLooks.Clear();
        plugin.Restyle();

        (int Status, string Type, int Size) Fetch(string path) =>
            Wait(
                Task.Run(() =>
                {
                    var r = http.GetAsync(path).Result;
                    return ((int)r.StatusCode, r.Content.Headers.ContentType!.MediaType!, r.Content.ReadAsByteArrayAsync().Result.Length);
                })
            );
        Ok("web: emoji pictures", Fetch("/api/picture?emoji=1f604") is (200, "image/png", > 500));
        Ok("web: the game's icons", Fetch("/api/picture?icon=88") is (200, "image/png", > 100), Fetch("/api/picture?icon=88"));
        Ok("web: a list of emoji", Fetch("/api/emoji") is (200, "application/json", > 50000));
        foreach (
            var bad in new[]
            {
                "/api/picture?emoji=../icon",
                "/api/picture?emoji=..%2F..%2Frepo",
                "/api/picture?emoji=C:%5CWindows%5Cx",
                "/api/picture?emoji=1f604%0A",
                "/api/picture?emoji=1f604.png",
                "/api/picture?emoji=",
                "/api/picture?icon=0",
                "/api/picture?icon=99999999999",
                "/api/picture?icon=-1",
                "/api/picture?plugin=5000",
                "/api/picture?plugin=-1",
                "/api/picture?plugin=..",
                "/api/picture",
                "/Emoji/1f604.png",
            }
        )
            Ok("web: no other files: " + bad, Fetch(bad).Status == 404, Fetch(bad));
    }

    private static string WebInk(uint c) => $"#{c & 255:x2}{(c >> 8) & 255:x2}{(c >> 16) & 255:x2}";

    // To look at in a browser: runs for the minutes in MURMUR_WEB, with someone talking now and then.
    private void ShowWebPage()
    {
        var c = plugin.Config;
        (c.WebPort, c.WebCode, c.Web) = (27271, "test-test", true);
        UseRealAssets();
        var raid = TabFolders.Add(c.Folders, "Raid", Convs.Party);
        TabFolders.Put(c.Folders, raid, Convs.Company);
        c.PeopleLooks["Sela Marsh@" + plugin.HomeWorld] = new NameLook
        {
            Gradient = true,
            Glow = true,
            Moves = true,
        };
        c.PeopleLooks["Juno Farrow@" + plugin.HomeWorld] = new NameLook { Gradient = true };
        (c.Layout, c.LineUp) = (
            Environment.GetEnvironmentVariable("MURMUR_ROWS") is null ? Murmur.Layout.Blocks : Murmur.Layout.Rows,
            false
        );
        c.BlockColours = true;
        plugin.Restyle();
        FillChat();
        c.TellWindow = false;
        plugin.People.AskSync = (p, _) => p == "LightlessSync" ? [200, 300, 500] : [300, 400];
        plugin.People.Refresh();
        Say(XivChatType.Say, "Sela Marsh", "\"Hello again!\" *waves* (( back from the shop )) :sparkles:");
        Say(XivChatType.Say, "Sela Marsh", "I found it");
        Say(XivChatType.Say, "Sela Marsh", "I found it");
        Say(XivChatType.Say, "Hale Winter", ":pizza: :heart:");
        Say(XivChatType.TellIncoming, "Sela Marsh", "are you around later?");
        var here = plugin.HomeWorld;
        var roster = plugin.Roster;
        (roster.Find, roster.Ready, roster.Ask) = (() => [Convs.Company, "ls1", "cw1"], _ => true, id => id != "ls1");
        roster.Read = id =>
            id == Convs.Company
                ? [new("Hazel Frost", here, Murmur.Game.Presence.Online, "Mist")]
                :
                [
                    new("Sela Marsh", here, Murmur.Game.Presence.Online, "Old Gridania"),
                    new("Juno Farrow", "Kujata", Murmur.Game.Presence.Away, "Limsa Lominsa Lower Decks, Kujata"),
                    new("Odile Pemberton", here, Murmur.Game.Presence.Online, "The Lavender Beds"),
                    new("Nell Ashby", "", Murmur.Game.Presence.Offline, ""),
                ];
        plugin.Window.Open(Convs.Home);
        Shot("web-game");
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
