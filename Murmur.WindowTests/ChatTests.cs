using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Lumina.Excel.Sheets;
using Murmur;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestChat()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Corin = "Corin Bly",
            Sela = "Sela Thorne",
            Miri = "Miri Ashdown";
        var here = plugin.HomeWorld;
        nint[] at = [100, 200, 300, 400, 500];
        plugin.People.ReadFriends = () =>
            [(Hale, here), (Sela, here), (Miri, Svc.Data.GetExcelSheet<World>().GetRow(56).Name.ExtractText())];
        plugin.People.ReadNearby = () =>
            [
                (at[0], Hale, here),
                (at[1], Juno, here),
                (at[2], Sela, here),
                (at[3], Corin, "Phoenix"),
                (at[4], Miri, Svc.Data.GetExcelSheet<World>().GetRow(56).Name.ExtractText()),
            ];
        plugin.People.AskSync = (p, _) => p == "LightlessSync" ? [at[1], at[2], at[4], 999] : [at[2]];
        Ok("marks are read", plugin.People.Refresh() && plugin.People.IsFriend(Hale, here) && !plugin.People.IsFriend(Juno, here), "");
        Ok(
            "pairs come from both plugins",
            plugin.People.SyncedBy(Juno, here) == "Lightless"
                && plugin.People.SyncedBy(Sela, here) == "Lightless and PlayerSync"
                && plugin.People.SyncedBy(Hale, here) == "",
            plugin.People.SyncedBy(Sela, here)
        );
        Ok("nothing new means no redraw", !plugin.People.Refresh(), "");
        plugin.People.AskSync = (_, _) => null;
        Ok("no sync plugin, no marks", plugin.People.Refresh() && plugin.People.SyncedBy(Juno, here) == "", "");
        plugin.People.AskSync = (p, _) => p == "LightlessSync" ? [at[1], at[2], at[4], 999] : [at[2]];
        plugin.People.Refresh();
        Say(XivChatType.Say, Hale, "is the couch taken");
        Say(XivChatType.Say, Juno, "by a cat, so yes :smile_cat:");
        Say(XivChatType.StandardEmote, Hale, "Hale Winter gently pats the cat.");
        Say(XivChatType.Say, Juno, "wait it let you?");
        Say(XivChatType.Say, Juno, "it bit me yesterday :sob: :sob:");
        Say(
            XivChatType.FreeCompany,
            Sela,
            new SeStringBuilder().AddText("maps tomorrow at half eight? ").AddUiForeground("bring food", 500).AddText(" :pizza:").Build()
        );
        Say(XivChatType.Say, Corin, "Wren, it knows what you did", 56);
        Say(XivChatType.FreeCompany, "Wren Halloway", "yes! I will bring snacks :heart:");
        plugin.Phrases.TryGet("Nice to meet you.", out var nice);
        Say(XivChatType.Party, Miri, SeString.Parse([.. "hi! "u8, .. Murmur.Text.AutoTranslate.Encode(nice)]));
        Say(XivChatType.TellIncoming, Miri, "save me a seat");
        Say(XivChatType.RandomNumber, Hale, "Random! Hale Winter rolls a 700 (out of 999).");
        Say(XivChatType.RandomNumber, Corin, "Random! Corin Bly rolls a 61 (out of 700).");
        Say(XivChatType.RandomNumber, Hale, "Random! Hale Winter rolls a 9 (out of 61).");
        Say(XivChatType.RandomNumber, Corin, "Random! Corin Bly rolls a 1 (out of 9).");
        Say(XivChatType.Yell, Corin, "Doors open in five! https://example.com/venue", 56);
        Fight(XivChatType.Damage, "You hit the target for 9999 damage.", XivChatRelationKind.LocalPlayer, XivChatRelationKind.EngagedEnemy);
        Fight(XivChatType.Healing, "You recover 1200 HP.", XivChatRelationKind.PartyMember, XivChatRelationKind.LocalPlayer);
        Fight(XivChatType.GainBuff, "You gain the effect of Sprint.", XivChatRelationKind.LocalPlayer, XivChatRelationKind.LocalPlayer);
        Fight(XivChatType.Damage, "A stranger hits the target.", XivChatRelationKind.OtherPlayer, XivChatRelationKind.EngagedEnemy);
        onChat!.DynamicInvoke(
            Fake.Of<IChatMessage>(
                ("get_LogKind", _ => XivChatType.Say),
                ("get_Sender", _ => throw new InvalidOperationException("broken on purpose"))
            )
        );
        Ok("a broken message is logged, not thrown", errors.RemoveAll(e => e.Contains("broken on purpose")) == 1);
        Frames(8);
        Shot("1-home");
        var link = LineOf("example.com");
        ClickOn(link.X + 20, link.Y + 8, 1);
        Ok("right-click copies a link", links.Count == 0 && copied is ["https://example.com/venue"], links.Count + " " + copied.Count);
        ClickOn(link.X + 20, link.Y + 8);
        Frames(3);
        Ok("a link asks before it opens", links.Count == 0 && Paint.Letters().Contains("Openthissite"), links.Count);
        Shot("1b-link");
        var beside = LineOf("Copylink");
        ClickOn(beside.X - 25, beside.Y + 6);
        Ok("and opens once when told to", links is ["https://example.com/venue"], links.Count);
        ClickOn(link.X + 20, link.Y + 8);
        Frames(3);
        beside = LineOf("Cancel");
        ClickOn(beside.X + 6, beside.Y + 6);
        Ok("Cancel doesn't", links.Count == 1 && !Paint.Letters().Contains("Openthissite"), links.Count);
        plugin.Config.AskLinks = false;
        ClickOn(link.X + 20, link.Y + 8);
        Ok("with the setting off it opens at once", links.Count == 2, links.Count);
        plugin.Config.AskLinks = true;
        ImGui.GetIO().AddMousePosEvent(700, 60);
        Frames(2);
        var home = plugin.Store.Get(Convs.Home);
        Ok("home has 10 messages", home.Count == 10, home.Count);
        Ok("tells and alerts stay out of home", home.All(m => m.Conv is not Convs.Alerts && !Convs.IsTell(m.Conv)));
        Ok("own message known", home.Count(m => m.Mine) == 1);
        Ok("my name is a mention", home.Count(m => m.Mention) == 1);
        Ok("the tell is unread", plugin.Store.Unread(plugin.Store.Tells.First()) == 1);
        Ok(
            "only my own fighting is kept, away from the rest",
            plugin.Store.Get(Convs.Battle).Count == 3 && plugin.Store.Get(Convs.Log).Count == 0,
            plugin.Store.Get(Convs.Battle).Count
        );
        Ok(
            "battle lines aren't unread, searched or anyone's messages",
            plugin.Store.Unread(Convs.Battle) == 0
                && plugin.Store.Search("target", 50).Count == 0
                && plugin.Store.Search("target", 50, true).Count == 1
        );
        Ok("phrase shows as text", home.Any(m => m.Text.Contains("Nice to meet you.")));
        Ok("death roll found", plugin.Store.Get(Convs.Alerts)[^1].Rolls is [700, 61, 9, 1]);

        plugin.Window.Focus(null, "");
        Frames(3);
        Ok("the box takes focus", plugin.Window.Input.Active);
        Type("so");
        Ok("typing works", Text() == "so", Text());
        Type(" happy :smi");
        Shot("2-suggest-emoji");
        Press(ImGuiKey.Tab);
        Ok("Tab puts in the emoji", Text().StartsWith("so happy :smil") && Text().EndsWith(": "), Text());
        Type("yes");
        Ok("typing carries on at the end", Text().EndsWith(": yes"), Text());
        Press(ImGuiKey.LeftArrow, 3);
        Type("oh ");
        Ok("typing in the middle", Text().EndsWith(": oh yes"), Text());
        Clear();
        Type("nice to me");
        Press(ImGuiKey.Tab);
        Ok("one Tab finds a phrase of several words", Text().StartsWith("«Nice to meet you.»") || List() > 0, Text());
        Clear();
        Type("oh hello");
        Press(ImGuiKey.Tab);
        Shot("3-phrases");
        Clear();
        plugin.Window.Input.SetText("I speak «Japanese language» a little :fox:", 0);
        Frames(3);
        Shot("3b-preview");
        Clear();
        Type("oh hello");
        Press(ImGuiKey.Tab);
        Ok("Tab on a word opens a list", List() > 1, List() + " in \"" + Text() + "\"");
        Press(ImGuiKey.Enter);
        Ok("picked with Enter, not sent", Text().Contains('«') && sent.Count == 0, Text() + sent.Count);
        Ok("still in the box", plugin.Window.Input.Active);
        Press(ImGuiKey.Enter);
        Ok("sent as a real phrase", sent is [var s0] && s0.StartsWith("/say oh <fixed("), string.Join('|', sent));
        Ok("box is empty and ready", Text() == "" && plugin.Window.Input.Active, Text());
        Type("a :hear");
        Ok(
            "a list that opens by itself says what Tab does",
            List() > 1 && Paint.Letters().Contains(":heart:Tab"),
            List() + Paint.Letters()
        );
        Shot("3c-by-itself");
        Press(ImGuiKey.DownArrow);
        Shot("3d-picked");
        Press(ImGuiKey.Enter);
        Ok(
            "Enter takes the one picked there",
            Text().StartsWith("a :hear") && Text().TrimEnd().EndsWith(':') && sent.Count == 1,
            Text() + sent.Count
        );
        Clear();
        Type("a :hear");
        Press(ImGuiKey.Enter);
        Ok("and sends when none is picked", sent.Count == 2 && Text() == "", Text() + sent.Count);
        sent.RemoveAt(1);

        plugin.Window.Focus(null, "/");
        Frames(2);
        Type("/");
        Ok("one slash, not two", Text() == "/", Text());
        Clear();

        Type("hello");
        Press(ImGuiKey.Tab);
        Press(ImGuiKey.Backspace, 5);
        Type("oh hello");
        Ok("an emptied box forgets the Tab list", Text() == "oh hello" && List() == 0, List() + " " + Text());
        Clear();

        Type("/pa");
        Frames(2);
        Shot("4-commands");
        var second = Items()[1].Insert;
        Hold(ImGuiKey.ModCtrl, ImGuiKey.LeftCtrl, ImGuiKey.Key2);
        Ok("Ctrl+2 takes the second", Text() == second || plugin.Window.Input.Target.Chan == Chan.Party, Text() + " / " + second);
        Clear();

        Type("/pa");
        Frames(2);
        Type("2");
        Frames(2);
        Ok("so does a 2 by itself", Text() == second || plugin.Window.Input.Target.Chan == Chan.Party, Text() + " / " + second);
        Clear();
        Type("/cwl");
        Frames(2);
        Type("1");
        Frames(2);
        Ok("a number that belongs there is typed", Text().StartsWith("/cwl1"), Text());
        Clear();
        Type("see you at 9");
        Frames(2);
        Ok("and one without a list", Text() == "see you at 9", Text());
        Clear();
        plugin.Config.CtrlNumbers = true;
        Type("/pa");
        Frames(2);
        Type("2");
        Frames(2);
        Ok("with the option, only with Ctrl", Text() == "/pa2", Text());
        plugin.Config.CtrlNumbers = false;
        Clear();

        plugin.Config.Suggests = false;
        Type("/pa");
        var alone = List();
        Clear();
        Type(":smi");
        Ok("autocomplete off: nothing opens by itself", alone == 0 && List() == 0, $"{alone} {List()}");
        Press(ImGuiKey.Tab);
        Ok("autocomplete off: Tab still opens it", List() > 1, List());
        Press(ImGuiKey.Escape);
        Clear();
        plugin.Config.Suggests = true;

        Type("half a thought");
        Press(ImGuiKey.Escape);
        Ok("Escape leaves and keeps the text", !plugin.Window.Input.Active && Text() == "half a thought", Text());
        plugin.Window.Focus(null, "");
        Frames(3);
        Type("!");
        Ok("coming back doesn't wipe it", Text() == "half a thought!", Text());
        Clear();
        Type(":smi");
        Press(ImGuiKey.Escape);
        Frames(3);
        Ok(
            "Escape only closes the list first",
            plugin.Window.Input.Active && List() == 0 && Text() == ":smi",
            $"{plugin.Window.Input.Active} {List()} {Text()}"
        );
        Clear();

        Type("/fc hello all");
        Ok(
            "/fc switches while typing",
            plugin.Window.Input.Target.Chan == Chan.FreeCompany && Text() == "hello all",
            plugin.Window.Input.Target + " " + Text()
        );
        Press(ImGuiKey.Enter);
        Type("/fc ");
        Clear();
        Ok("sent to the company", sent[^1] == "/freecompany hello all", sent[^1]);
        Type("/r on my way");
        Ok(
            "/r goes to the last tell",
            plugin.Window.Input.Target is { Chan: Chan.Tell, Name: Miri } && Text() == "on my way",
            plugin.Window.Input.Target
        );
        Press(ImGuiKey.Enter);
        Ok("tell sent with name and world", sent[^1].StartsWith("/tell Miri Ashdown@") && sent[^1].EndsWith(" on my way"), sent[^1]);
        var soFar = sent.Count;
        Type("/p");
        Press(ImGuiKey.Enter);
        Ok(
            "/p and Enter switches to party and sends nothing",
            plugin.Window.Input is { Target.Chan: Chan.Party, Active: true } && Text() == "" && sent.Count == soFar,
            plugin.Window.Input.Target + " " + Text()
        );
        plugin.Config.SwitchAsTyped = false;
        Type("/s");
        Press(ImGuiKey.Enter);
        Ok("also when it doesn't switch while typing", plugin.Window.Input.Target.Chan == Chan.Say && sent.Count == soFar);
        Type("/p hi");
        Press(ImGuiKey.Enter);
        Ok("one line to the party stays one line", plugin.Window.Input.Target.Chan == Chan.Say && sent[^1] == "/p hi", sent[^1]);
        plugin.Config.SwitchAsTyped = true;
        Type("/r");
        Press(ImGuiKey.Enter);
        Ok("/r and Enter goes to the last tell", plugin.Window.Input.Target is { Chan: Chan.Tell, Name: Miri });
        Type("/s ");
        Type("/dance motion");
        Press(ImGuiKey.Enter);
        Ok("commands go through as they are", sent[^1] == "/dance motion", sent[^1]);
        Type("/e test");
        Press(ImGuiKey.Enter);
        Ok("echo doesn't stick", sent[^1] == "/e test" && plugin.Window.Input.Target.Chan == Chan.Say, sent[^1]);
        Press(ImGuiKey.UpArrow);
        Ok("Up brings back the last line", Text() == "/e test", Text());
        Press(ImGuiKey.UpArrow, 2);
        Press(ImGuiKey.DownArrow, 4);
        Clear();

        var before = sent.Count;
        var post = string.Join(' ', Enumerable.Range(1, 130).Select(i => "lantern" + i));
        plugin.Window.Input.SetText(post, post.Length);
        Frames(3);
        Shot("5-long");
        Press(ImGuiKey.Enter);
        Ok("one press sends one part", sent.Count == before + 1 && sent[^1].EndsWith("(1/3)"), sent.Count - before + " " + sent[^1][^12..]);
        Press(ImGuiKey.Enter);
        Press(ImGuiKey.Enter);
        Ok(
            "three presses send it all",
            sent.Count == before + 3 && Text() == "" && sent[^1].EndsWith("(3/3)") && sent[^1].Contains("lantern130"),
            sent[^1]
        );

        plugin.Window.ShowOnly(Juno, here);
        Frames(4);
        Shot("5b-only");
        var theirs = plugin.Window.Search.Theirs;
        Ok("filter shows only that player", theirs.Count == 3 && theirs.TrueForAll(m => m.Name == Juno), theirs.Count);
        Say(XivChatType.FreeCompany, Juno, "and in another channel");
        Say(XivChatType.Say, Hale, "not me");
        Frames(3);
        theirs = plugin.Window.Search.Theirs;
        Ok("filter follows new messages in any channel", theirs.Count == 4, theirs.Count);
        Ok("your side of a tell is included", plugin.Store.From(Miri, here, 100).Exists(m => m.Name == Miri), "");
        plugin.Window.Open(Convs.Home);
        Frames(3);

        var clock = DateTime.Now;
        plugin.Previews.Now = () => clock;
        var pills = (System.Collections.ICollection)plugin.Previews.GetType().GetField("notes", Any)!.GetValue(plugin.Previews)!;
        void Wait(double s)
        {
            for (var i = 0; i < s * 20; i++)
            {
                clock = clock.AddSeconds(0.05);
                Frames(1);
            }
        }
        plugin.Previews.Seen(Convs.Alerts);
        foreach (var c in plugin.Store.Tells.ToList())
            plugin.Previews.Seen(c);
        ImGui.GetIO().AddMousePosEvent(700, 60);
        Say(XivChatType.TellIncoming, Miri, "are you coming?");
        Wait(5);
        Say(XivChatType.Echo, "", "a quieter note");
        Wait(1);
        Shot("5c-pills");
        Wait(5.6);
        Shot("5d-fading");
        Wait(0.6);
        Ok("the first pill ran out, the second is still there", pills.Count == 1, pills.Count);
        ImGui.GetIO().AddMousePosEvent(plugin.Window.At.X + 40, plugin.Window.At.Y - 20);
        Wait(20);
        Ok("pointing at a pill holds it", pills.Count == 1, pills.Count);
        ImGui.GetIO().AddMousePosEvent(700, 60);
        Wait(12);
        Ok("and it goes once you look away", pills.Count == 0, pills.Count);

        plugin.Previews.Seen(Convs.Alerts);
        plugin.Window.Open(Convs.Alerts);
        Say(XivChatType.NoviceNetwork, Hale, "novice chatter");
        Say(XivChatType.Ls1, Juno, "linkshell chatter");
        Say(XivChatType.Ls2, Sela, "more chatter");
        Wait(4);
        Say(XivChatType.TellIncoming, Miri, "psst");
        Wait(0.5);
        Shot("5f-tell-first");
        var all = pills.Cast<object>().ToList();
        string Where(object n) => ((Murmur.Store.ChatMessage)n.GetType().GetField("Message")!.GetValue(n)!).Conv;
        bool IsUp(string conv) => all.Exists(n => Where(n) == conv && (bool)n.GetType().GetField("Up")!.GetValue(n)!);
        Ok(
            "a tell shows at once and the newest other steps back",
            IsUp(Convs.Tell(Miri, here)) && IsUp("ls1") && !IsUp("ls2"),
            string.Join(",", all.Select(n => Where(n) + IsUp(Where(n))))
        );
        Wait(9);
        all = pills.Cast<object>().ToList();
        Ok("the one that stepped back returns", IsUp("ls2"), string.Join(",", all.Select(Where)));
        Wait(9);
        Ok("nothing is left over", pills.Count == 0, pills.Count);
        plugin.Window.Open(Convs.Home);

        {
            var clock2 = DateTime.UnixEpoch.AddYears(50);
            ulong held = 7;
            bool on = true,
                busy = false;
            var sets = 0;
            using var h = new Murmur.Game.HoverFocus(() => on)
            {
                Now = () => clock2,
                Get = () => held,
                Set = id =>
                {
                    held = id;
                    sets++;
                },
                Busy = () => busy,
                Find = (n, _) =>
                    n switch
                    {
                        "Near" => 100ul,
                        "Also" => 200ul,
                        _ => 0,
                    },
            };
            void Point(string? who, double seconds)
            {
                for (var i = 0; i < seconds * 60; i++)
                {
                    clock2 = clock2.AddSeconds(1 / 60.0);
                    if (who is not null)
                        h.Over(who, "");
                    h.Update();
                }
            }
            Point("Near", 0.08);
            Ok("a quick sweep changes nothing", held == 7 && sets == 0);
            Point("Near", 1);
            Ok("pointing focuses once", held == 100 && sets == 1, sets);
            Point("Also", 1);
            Ok("moving to another name", held == 200);
            Point(null, 0.5);
            Ok("moving off restores", held == 7);
            Point("Far", 1);
            Ok("someone away changes nothing", held == 7);
            Point("Near", 1);
            held = 55;
            Point(null, 0.5);
            Ok("a focus you set meanwhile stays", held == 55);
            Point("Near", 1);
            busy = true;
            Point("Near", 0.1);
            Ok("combat gives it back at once", held == 55);
            busy = false;
            Point(null, 0.5);
            on = false;
            Point("Near", 1);
            Ok("off means off", held == 55);
            on = true;
            held = 0;
            Point("Near", 1);
            Ok("from no focus", held == 100);
            h.Dispose();
            Ok("unloading restores", held == 0);
        }

        plugin.ReadLinkshells = () => ["ls1", "ls3", "cw2"];
        for (var until = DateTime.Now.AddSeconds(1.2); DateTime.Now < until; )
            Frames(1);
        Ok(
            "every linkshell has a tab, also quiet ones",
            string.Join(",", plugin.Linkshells) == "ls1,ls2,ls3,cw2",
            string.Join(",", plugin.Linkshells)
        );
        plugin.Config.QuietShells = ["ls1", "cw2"];
        Ok(
            "a hidden one still shows once it has messages",
            string.Join(",", plugin.Linkshells) == "ls1,ls2,ls3",
            string.Join(",", plugin.Linkshells)
        );
        plugin.Config.QuietShells = [];
        Shot("5l-linkshells");

        var looking = new List<(string, string)>();
        var time = DateTime.Now;
        plugin.Watchers.Clock = () => time;
        plugin.Watchers.Read = _ => looking;
        void Look(params string[] who)
        {
            looking = who.Select(w => (w, here)).ToList();
            time = time.AddSeconds(1);
            Frames(2);
        }
        Look(Hale);
        Look(Hale, Juno);
        Ok("two are looking, newest first", plugin.Watchers.Count == 2 && plugin.Watchers.All[0].Name == Juno, plugin.Watchers.Count);
        Look(Juno, Sela);
        Ok(
            "who left is kept below",
            plugin.Watchers.Count == 2
                && plugin.Watchers.All is [{ Name: Sela, Now: true }, { Name: Juno, Now: true }, { Name: Hale, Now: false }],
            string.Join(",", plugin.Watchers.All.Select(w => w.Name))
        );
        Ok(
            "one popup for all three",
            string.Join(",", plugin.WatchPopup.Who.Select(w => w.Name)) == $"{Hale},{Juno},{Sela}",
            string.Join(",", plugin.WatchPopup.Who.Select(w => w.Name))
        );
        plugin.Neighbours.Read = () => [new(Corin, "Phoenix", 31.4f), new(Sela, here, 2.2f), new(Juno, here, 8.7f), new(Hale, here, 5)];
        for (var until = DateTime.Now.AddSeconds(1.1); DateTime.Now < until; )
            Frames(1);
        Shot("5j-side-closed");
        void ClickAt(float x, float y)
        {
            ImGui.GetIO().AddMousePosEvent(x, y);
            Frames(2);
            ImGui.GetIO().AddMouseButtonEvent(0, true);
            Frames(2);
            ImGui.GetIO().AddMouseButtonEvent(0, false);
            Frames(3);
            ImGui.GetIO().AddMousePosEvent(800, 20);
            Frames(2);
        }

        var edge = plugin.Window.At.X + plugin.Window.Width;
        ClickAt(edge + 90, plugin.Side.Pointer.Y);
        Ok("clicking the popup opens the list", plugin.Side.Tab == "looking" && plugin.WatchPopup.Who.Count == 0, plugin.Side.Tab);
        time = time.AddSeconds(100);
        Look(Juno, Hale);
        time = time.AddSeconds(75);
        Look(Juno);
        Ok("coming back later is a new line in the log", plugin.Watchers.All.Count(w => w.Name == Hale) == 2, plugin.Watchers.All.Count);
        Ok("no popup with the list open", plugin.WatchPopup.Who.Count == 0);
        Shot("5j-side-looking");
        ClickAt(edge + 12, plugin.Window.At.Y + 65);
        Ok("the other tab opens its list", plugin.Side.Tab == "zone", plugin.Side.Tab);
        Look(Juno, Sela);
        Ok("popup for someone new beside it", plugin.WatchPopup.Who is [{ Name: Sela }], plugin.WatchPopup.Who.Count);
        Shot("5k-side-zone");
        Look(Juno);
        Look(Juno, Sela);
        Ok("nobody is announced twice in a row", plugin.WatchPopup.Who.Count == 1);
        Ok("nearest first", plugin.Neighbours.All[0].Name == Sela && plugin.Neighbours.All[3].Name == Corin);
        ClickAt(edge + 12, plugin.Window.At.Y + 65);
        Ok("clicking an open tab closes it", plugin.Side.Tab == "", plugin.Side.Tab);
        plugin.Watchers.Clear();
        Ok("clearing keeps those still looking", plugin.Watchers.All.Count == 2, plugin.Watchers.All.Count);

        var place = plugin.Window.At;
        ImGui.SetWindowPos("Murmur###MurmurMain", new Vector2(W - plugin.Window.Width - 5, place.Y));
        plugin.Side.Show("zone");
        Frames(3);
        Ok("tabs go left at the edge of the screen", plugin.Side.OnLeft && plugin.Side.Pointer.X < plugin.Window.At.X, plugin.Side.Pointer);
        Shot("5k-side-left");
        Ok("a short list has a short background", !plugin.Side.Full);
        plugin.Neighbours.Read = () =>
            Enumerable.Range(1, 40).Select(i => new Murmur.Game.Neighbours.Person("Extra " + (char)('A' + (i % 26)), here, i));
        for (var until = DateTime.Now.AddSeconds(0.6); DateTime.Now < until; )
            Frames(1);
        Shot("5k-side-full");
        Ok("a long one stops at the chat's height", plugin.Side.Full);
        TestCopies();
        plugin.Neighbours.Read = () => [];
        for (var until = DateTime.Now.AddSeconds(0.6); DateTime.Now < until; )
            Frames(1);
        Shot("5k-side-empty");
        plugin.Side.Show("");
        ImGui.SetWindowPos("Murmur###MurmurMain", place);
        Frames(3);
        Ok("and back", !plugin.Side.OnLeft);
        Look();
        Ok("nobody", plugin.Watchers.Count == 0);

        plugin.Window.Input.SetTarget(Target.Say);
        Frames(2);

        plugin.Settings.NewTab();
        var mine = plugin.Config.Tabs[0];
        Frames(4);
        Ok(
            "a new tab opens empty, with its editor",
            plugin.Window.View == mine.Id && plugin.Settings.IsOpen && plugin.Store.Get(mine.Id).Count == 0
        );
        (mine.Name, mine.Icon) = ("Raid night", (int)Dalamud.Interface.FontAwesomeIcon.Shield);
        mine.From = [Convs.Party, Convs.Company, Sources.Tells, "ls2"];
        plugin.TabsChanged();
        plugin.Window.Open(mine.Id);
        ImGui.SetWindowPos("Murmur settings###MurmurSettings", new Vector2(450, 10));
        Frames(6);
        Shot("5m-own-tab");
        Ok(
            "it mixes its channels",
            plugin.Store.Get(mine.Id).Select(m => m.Source).Distinct().Order().SequenceEqual(new[] { "fc", "ls2", "party", "tells" }),
            string.Join(",", plugin.Store.Get(mine.Id).Select(m => m.Source).Distinct())
        );
        Ok("typing goes to its first channel", plugin.Window.Input.Target == new Target(Chan.Party), plugin.Window.Input.Target);
        plugin.Window.Open(Convs.Alerts);
        var had = plugin.Previews.Up + plugin.Previews.Waiting;
        Say(XivChatType.FreeCompany, Juno, "one for the tab");
        Frames(2);
        Ok(
            "unread on the tab and the channel",
            plugin.Store.Unread(mine.Id) >= 1 && plugin.Store.Unread(Convs.Company) == 1,
            plugin.Store.Unread(mine.Id)
        );
        plugin.Window.Open(mine.Id);
        Frames(2);
        Ok(
            "opening the tab clears both, and the preview",
            plugin.Store.Unread(mine.Id) == 0
                && plugin.Store.Unread(Convs.Company) == 0
                && plugin.Previews.Up + plugin.Previews.Waiting <= had
        );
        Say(XivChatType.FreeCompany, Juno, "seen right away");
        Frames(2);
        Ok(
            "nothing is unread while you look at it",
            plugin.Store.Unread(Convs.Company) == 0 && plugin.Previews.Up + plugin.Previews.Waiting <= had
        );
        plugin.Settings.IsOpen = false;
        plugin.Config.HiddenTabs = [Convs.Near, Convs.Log, "ls1"];
        plugin.Window.TogglePop(mine.Id);
        Frames(6);
        Shot("5m-own-panel");
        Ok("it can be its own panel", plugin.IsPopped(mine.Id));
        plugin.Config.HiddenTabs = [];
        plugin.Config.Tabs.Clear();
        plugin.TabsChanged();
        Frames(3);
        Ok(
            "deleting it closes everything of it",
            !plugin.IsPopped(mine.Id) && plugin.Window.View == Convs.Home && plugin.Config.Popouts.Count == 0
        );
        foreach (var c in new[] { Convs.Company, Convs.Home })
            plugin.Previews.Seen(c);

        ulong focus = 0;
        plugin.HoverFocus.Find = (n, _) => n == Sela ? 42ul : 0;
        plugin.HoverFocus.Get = () => focus;
        plugin.HoverFocus.Set = id => focus = id;
        plugin.HoverFocus.Busy = () => false;
        plugin.Window.Open(Convs.Company);
        Frames(3);
        ImGui.GetIO().AddMousePosEvent(90, 264);
        for (var until = DateTime.Now.AddSeconds(0.4); DateTime.Now < until; )
            Frames(1);
        Ok("pointing at a name focuses them", focus == 42, focus);
        ImGui.GetIO().AddMousePosEvent(700, 60);
        for (var until = DateTime.Now.AddSeconds(0.3); DateTime.Now < until; )
            Frames(1);
        Ok("and lets go again", focus == 0, focus);

        plugin.Window.Open(Convs.Home);
        plugin.Duel.Targeted = () => null;
        plugin.Duel.Open();
        Frames(4);
        Shot("5g-duel-pick");
        plugin.Duel.Targeted = () => (Hale, here);
        plugin.Duel.Open();
        Ok("the target becomes the opponent", plugin.Duel.Duel?.Name == Hale);
        SeString Dice(int max, int roll) =>
            new SeStringBuilder()
                .Add(new Dalamud.Game.Text.SeStringHandling.Payloads.IconPayload((BitmapFontIcon)54))
                .AddText($"Random! (1-{max}) ")
                .Add(new Dalamud.Game.Text.SeStringHandling.Payloads.IconPayload((BitmapFontIcon)73))
                .AddText(roll.ToString())
                .Add(new Dalamud.Game.Text.SeStringHandling.Payloads.IconPayload((BitmapFontIcon)55))
                .Build();
        var sentBefore = sent.Count;
        var press = typeof(Murmur.UI.DuelWindow).GetMethod("RollNow", Any)!;
        press.Invoke(plugin.Duel, [plugin.Duel.Duel]);
        Frames(3);
        Ok("Roll sends /random", sent.Count == sentBefore + 1 && raw == "/random", raw);
        Ok(
            "a number is only given when it isn't 999",
            Murmur.UI.DuelWindow.Command("", 640) == "/random 640" && Murmur.UI.DuelWindow.Command("party", 999) == "/dice party 999"
        );
        Say(XivChatType.RandomNumber, "", "Random! You roll a 640.");
        Say(XivChatType.RandomNumber, "", "Random! Corin Bly rolls a 12 (out of 640).");
        Say(XivChatType.Party, Hale, "Random! (1-640) 1");
        Ok(
            "my roll counts, others and typed ones don't",
            plugin.Duel.Duel!.Rolls.Count == 1 && !plugin.Duel.Duel.MyTurn,
            plugin.Duel.Duel.Rolls.Count
        );
        Say(XivChatType.Party, Hale, Dice(640, 211));
        Ok(
            "their /dice counts",
            plugin.Duel.Duel.Rolls.Count == 2 && plugin.Duel.Duel.MyTurn && plugin.Duel.Duel.Next == 211,
            plugin.Duel.Duel.Rolls.Count
        );
        plugin.Config.DuelWith = "party";
        press.Invoke(plugin.Duel, [plugin.Duel.Duel]);
        Frames(3);
        Ok("Roll sends /dice to the channel", raw == "/dice party 211", raw);
        Say(XivChatType.Party, "Wren Halloway", Dice(211, 48));
        Say(XivChatType.RandomNumber, "", "Random! Hale Winter rolls a 17 (out of 48).");
        plugin.Previews.Seen(Convs.Alerts);
        Frames(4);
        Shot("5h-duel-turn");
        Say(XivChatType.Party, "Wren Halloway", Dice(17, 5));
        Say(XivChatType.RandomNumber, "", "Random! Hale Winter rolls a 1 (out of 5).");
        Frames(4);
        Shot("5i-duel-won");
        Ok("a win is counted", plugin.Duel.Duel.Won == 1 && plugin.Duel.Duel.Over);
        Ok("nothing was rolled without a press", sent.Count == sentBefore + 2, sent.Count - sentBefore);
        var chain = plugin.Store.Get(Convs.Alerts).Last(m => m.Rolls is not null).Rolls!;
        Ok("the chain has both kinds of roll", chain is [640, 211, 48, 17, 5, 1], string.Join(' ', chain));
        plugin.Duel.IsOpen = false;
        Say(XivChatType.Party, Hale, Dice(999, 875));
        Ok("a roll while it's closed isn't swallowed", !plugin.Store.Get(Convs.Party)[^1].Quiet);
        plugin.Duel.Open();
        Ok("open again: their roll is there", plugin.Duel.Duel is { MyTurn: true, Next: 875, Won: 1 }, plugin.Duel.Duel?.Next);
        plugin.Duel.IsOpen = false;
        Say(XivChatType.RandomNumber, "", "Random! Corin Bly rolls a 412.");
        plugin.Duel.Targeted = () => ("Corin Bly", here);
        plugin.Duel.Open();
        Ok(
            "a new target's earlier roll is there",
            plugin.Duel.Duel is { Name: "Corin Bly", MyTurn: true, Next: 412 },
            plugin.Duel.Duel?.Next
        );
        Frames(4);
        Shot("5j-duel-late");
        plugin.Duel.IsOpen = false;
        plugin.Config.DuelWith = "";
        plugin.Previews.Seen(Convs.Alerts);
        plugin.Previews.Seen(Convs.Party);
        foreach (var c in plugin.Store.Tells.ToList())
            plugin.Previews.Seen(c);

        string[] crowd = ["Ada Marsh", "Bram Holt", "Cleo Finch", "Dov Pike", "Enid Vale"];
        foreach (var who in crowd)
            Say(XivChatType.TellIncoming, who, "hello from " + who.Split(' ')[0]);
        Say(XivChatType.TellIncoming, crowd[0], "one more thing");
        Wait(0.5);
        Shot("5e-queue");
        Ok("three show, two wait", plugin.Previews is { Up: 3, Waiting: 2 }, plugin.Previews.Up + " " + plugin.Previews.Waiting);
        Wait(12);
        Ok("the two waiting take their turn", plugin.Previews is { Up: 2, Waiting: 0 }, plugin.Previews.Up + " " + plugin.Previews.Waiting);
        Wait(6);
        Ok("with their full time", plugin.Previews.Up == 2, plugin.Previews.Up);
        Wait(6.5);
        Ok("and then they go", plugin.Previews.Up == 0, plugin.Previews.Up);
        plugin.Config.PreviewMax = 1;
        foreach (var who in crowd)
            Say(XivChatType.TellIncoming, who, "again");
        Wait(0.5);
        Ok("the limit is a setting", plugin.Previews is { Up: 1, Waiting: 4 }, plugin.Previews.Up + " " + plugin.Previews.Waiting);
        plugin.Config.Shown = false;
        Wait(20);
        plugin.Config.Shown = true;
        Wait(0.2);
        Ok("time stands still while hidden", plugin.Previews is { Up: 1, Waiting: 4 }, plugin.Previews.Up + " " + plugin.Previews.Waiting);
        plugin.Config.PreviewMax = 3;
        foreach (var who in crowd)
        {
            var c = Convs.Tell(who, here);
            plugin.Previews.Seen(c);
            plugin.Store.Close(c);
        }
        Ok("reading them clears them", plugin.Previews is { Up: 0, Waiting: 0 }, plugin.Previews.Waiting);
        plugin.Previews.Now = () => DateTime.UtcNow;
        plugin.Window.Focus(null, "");
        Frames(3);

        TestFeatures(here);
        plugin.Window.Open(Convs.Home);
        plugin.Window.Focus(null, "");
        Frames(3);

        Clear();
        Type("look");
        plugin.Window.Input.AddLink(Murmur.Game.LinkCatcher.Placeholder(1096)!);
        Frames(3);
        Ok("a link is added after what was typed", Text() == "look <item> ", Text());
        plugin.Window.Input.AddLink("<item>");
        Frames(3);
        Type("nice");
        Ok("linking twice adds one, and typing goes on", Text() == "look <item> nice", Text());
        Press(ImGuiKey.Enter);
        Ok("the link is sent for the game to fill in", raw.EndsWith(" look <item> nice"), raw);
        var names = new uint[] { 1042, 1048, 1096, 1114, 1120 }.Select(Murmur.Game.LinkCatcher.Placeholder);
        Ok("every kind of link is known", string.Join("", names) == "<quest><flag><item><status><pfinder>", string.Join("", names));
        Ok("other numbers are left to the game", Murmur.Game.LinkCatcher.Placeholder(999999) is null);

        for (var i = 0; i < 3; i++)
            Say(XivChatType.TellIncoming, Miri, "are you there?");
        plugin.Window.Open(plugin.Store.Tells.First());
        Frames(4);
        Shot("6-tell");
        plugin.Window.Open(Convs.Company);
        Frames(4);
        Shot("6b-company");
        plugin.Window.Open(Convs.Alerts);
        Frames(4);
        Shot("7-alerts");
        plugin.Window.Open(Convs.Battle);
        Frames(4);
        Shot("7b-battle");
        Say(XivChatType.PvPTeam, Miri, "HxH all three", 56);
        plugin.Window.Open(Convs.Pvp);
        Frames(4);
        Shot("7c-icons");
        plugin.Window.Open(Convs.Home);
        var picker = plugin.Window.Input.GetType().GetField("picker", Any)!.GetValue(plugin.Window.Input)!;
        var tab = picker.GetType().GetField("tab", Any)!;
        picker.GetType().GetMethod("Open")!.Invoke(picker, null);
        Frames(30);
        Shot("8-picker");
        for (var i = 1; i < 4; i++)
        {
            tab.SetValue(picker, i);
            Frames(3);
            if (i < 3)
                Shot("8-picker-" + i);
        }
        Press(ImGuiKey.Escape);
        Frames(2);
        plugin.Settings.IsOpen = true;
        Frames(4);
        foreach (var chapter in plugin.Settings.Chapters)
        {
            SettingsPage(chapter.Topics[0].Name);
            plugin.Config.FoldedSettings.Clear();
            Frames(3);
            Shot("9-settings-" + chapter.Name);
        }
        plugin.Settings.IsOpen = false;
        plugin.Window.TogglePop(Convs.Company);
        Frames(4);
        ImGui.GetIO().AddMousePosEvent(200, 300);
        Frames(1);
        plugin.Window.OpenPlayer(Hale, "Gilgamesh");
        Frames(4);
        Shot("10-popout-and-menu");
        Press(ImGuiKey.Escape);
        foreach (var (theme, rows) in new[] { ("Smoke", false), ("Paper", false), ("Smoke", true) })
        {
            plugin.Config.Theme = theme;
            plugin.Config.Layout = rows ? Layout.Rows : Layout.Blocks;
            plugin.Save();
            Frames(4);
            Shot("11-" + theme + (rows ? "-rows" : ""));
        }

        plugin.Window.TogglePop(Convs.Company);
        Frames(3);
        plugin.Config.Battle = Murmur.BattleScope.Everyone;
        plugin.Window.Open(Convs.Battle);
        var fight = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 300; i++)
        {
            for (var k = 0; k < 10; k++)
                Fight(
                    XivChatType.Damage,
                    $"Someone hits the target for {i * k} damage.",
                    XivChatRelationKind.OtherPlayer,
                    XivChatRelationKind.EngagedEnemy
                );
            Frames(1);
        }
        Console.WriteLine($"a big fight, ten lines every frame: {fight.ElapsedMilliseconds / 300.0:0.0} ms a frame");
        plugin.Window.Open(Convs.Home);

        var rng = new Random(5);
        for (var i = 0; i < 700; i++)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(plugin.Window.At.X + rng.Next(0, 420), plugin.Window.At.Y + rng.Next(-60, 290));
            io.AddMouseWheelEvent(0, rng.Next(-1, 2));
            var button = rng.Next(4) == 0 ? 1 : 0;
            io.AddMouseButtonEvent(button, true);
            Frames(1);
            io.AddMouseButtonEvent(button, false);
            Frames(1);
            // That would open a port.
            plugin.Config.Web = false;
            if (i % 20 == 0)
                Say(i % 40 == 0 ? XivChatType.Say : XivChatType.FreeCompany, i % 60 == 0 ? Hale : Sela, "message number " + i);
        }

        // ImGui spreads them over more frames than they were given in.
        for (var i = 0; i < 5000 && ImGui.GetCurrentContext().InputEventsQueue.Size > 0; i++)
        {
            Frames(1);
            plugin.Config.Web = false;
        }

        Ok("700 random clicks survived", true);
        Console.WriteLine($"links caught instead of opened: {links.Count}, copies caught: {copied.Count}");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 3000; i++)
            Say(
                XivChatType.Say,
                i % 3 == 0 ? Hale : Juno,
                $"line {i} with a few more words to make it wrap onto a second line now and then :smile:"
            );
        Console.WriteLine($"3000 messages received in {sw.ElapsedMilliseconds} ms");
        plugin.Window.Open(Convs.Home);
        sw.Restart();
        Frames(1);
        Console.WriteLine($"first frame after them {sw.ElapsedMilliseconds} ms");
        sw.Restart();
        Frames(200);
        Console.WriteLine($"then {sw.Elapsed.TotalMilliseconds / 200:0.00} ms a frame");
        sw.Restart();
        for (var i = 0; i < 100; i++)
        {
            Say(XivChatType.Say, Hale, "busy room " + i);
            Frames(1);
        }
        Console.WriteLine($"with a new message every frame {sw.Elapsed.TotalMilliseconds / 100:0.00} ms");
    }
}
