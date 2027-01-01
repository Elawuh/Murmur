using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Lumina.Excel.Sheets;
using Murmur;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    private void TestTyping()
    {
        const string Miri = "Miri Ashdown",
            Hale = "Hale Winter",
            Juno = "Juno Farrow";
        var (w, config, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        var input = w.Input;
        var world = Svc.Data.GetExcelSheet<World>().GetRow(56).Name.ExtractText();
        var tell = Convs.Tell(Miri, world);
        void Settle(double s = 0.15)
        {
            for (var until = DateTime.Now.AddSeconds(s); DateTime.Now < until; )
                Frames(1);
        }
        void Tick()
        {
            typeof(Murmur.Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
            Frames(2);
        }
        string See()
        {
            Frames(2);
            return Paint.Letters();
        }
        void Fresh(string conv)
        {
            w.Open(conv);
            w.Focus(null, "");
            Frames(3);
            Clear();
        }
        void Pick(string letters, int button = 0)
        {
            var at = LineOf(letters);
            ClickOn(at.X + 6, at.Y + 9, button);
            Frames(4);
        }
        void Set(object o, string field, object? v) => o.GetType().GetField(field, Any)!.SetValue(o, v);
        for (var i = 0; i < 400 && plugin.Spelling.Language.Length == 0; i++)
            Thread.Sleep(5);
        Settle(0.3);

        Fresh(Convs.Near);
        Type("teh");
        Settle();
        Type(" ");
        Settle();
        Ok("off unless turned on", input.Text == "teh ", input.Text);
        config.AutoCorrect = true;
        Clear();
        Type("teh");
        Settle();
        Type(" ");
        Settle();
        Ok("a typo is put right after a space", input.Text == "the ", input.Text);
        Type("cat");
        Ok("and typing goes on", input.Text == "the cat", input.Text);
        Clear();
        Type("I recieve");
        Settle();
        Type(" ");
        Settle();
        Ok("further on too", input.Text == "I receive ", input.Text);
        Press(ImGuiKey.Backspace);
        Frames(3);
        Ok("Backspace brings back what was typed", input.Text == "I recieve ", input.Text);
        Type("it");
        Settle();
        Ok("and typing goes on after that", input.Text == "I recieve it", input.Text);
        Clear();
        Type("recieve");
        Settle();
        Type(" ");
        Settle();
        Ok("then that word is left alone", input.Text == "recieve ", input.Text);
        Clear();
        Type("Teh wierd");
        Settle();
        Type(" ");
        Settle();
        Ok("only when it's obvious", input.Text == "Teh wierd ", input.Text);
        Clear();
        plugin.Compose.Open();
        Frames(6);
        Type("so teh");
        Settle();
        Type(" ");
        Frames(1);
        Type("e");
        Type("nd");
        Settle();
        Ok("the big box too, with no letter lost", input.Text == "so the end", input.Text);
        plugin.Compose.IsOpen = false;
        plugin.Compose.OnClose();
        Frames(4);
        Clear();
        config.AutoCorrect = false;

        void Enter()
        {
            Press(ImGuiKey.Enter);
            Frames(3);
        }
        Set(input, "spoke", null);
        sent.Clear();
        Fresh(Convs.Company);
        Type("hi all");
        Enter();
        Ok("no question when you weren't talking elsewhere", sent.Count == 1, string.Join("|", sent));
        Fresh(Convs.Party);
        Type("pull in ten");
        Enter();
        Frames(3);
        Ok("nor in the party", sent.Count == 2, sent.Count);
        Fresh(Convs.Company);
        Type("love you");
        Enter();
        Ok(
            "the first one to the company waits",
            sent.Count == 2 && input.Asking && input.Text == "love you" && See().Contains("ThisgoestoFreeCompany"),
            See()
        );
        Enter();
        Ok("a doubled press is not an answer", sent.Count == 2 && input.Asking);
        // Not before the doubled press: a picture takes too long for that on a busy PC.
        Shot("61-asks");
        Settle(0.5);
        Enter();
        Ok("a second Enter sends it", sent.Count == 3 && sent[^1].Contains("love you") && !input.Asking, string.Join("|", sent));
        Type("again");
        Enter();
        Ok("and it doesn't ask again there", sent.Count == 4, sent.Count);
        Fresh(Convs.Party);
        Type("ok");
        Enter();
        Type("/sh ");
        Frames(3);
        Type("selling cats");
        Enter();
        Ok("no question for a channel typed on purpose", sent.Count == 6 && sent[^1].Contains("/shout"), string.Join("|", sent));
        Fresh(Convs.Party);
        Type("ok");
        Enter();
        Fresh(Convs.Company);
        Type("oops");
        Enter();
        Fresh(Convs.Party);
        Ok("going elsewhere drops the question", !input.Asking && sent.Count == 7);
        config.AskFirst = false;
        Fresh(Convs.Company);
        Enter();
        Clear();
        Type("no");
        Enter();
        Ok("off is off", sent[^1].Contains("no") && !input.Asking, string.Join("|", sent));
        config.AskFirst = true;
        Clear();

        config.EmojiUse.Clear();
        config.EmoteUse.Clear();
        Fresh(Convs.Near);
        Type("yay :pizza: :pizza: :cat:");
        Enter();
        Type(":pizza:");
        Press(ImGuiKey.Escape);
        Frames(2);
        w.Focus(null, "");
        Frames(3);
        Enter();
        Clear();
        Ok(
            "emoji are counted when sent",
            config.EmojiUse.Count == 2 && config.EmojiUse["pizza"].Score > config.EmojiUse["cat2"].Score,
            string.Join(",", config.EmojiUse.Select(x => x.Key + x.Value.Score))
        );
        Ok(
            "an emote is known by its short command too",
            plugin.Actions.EmoteOf("/wave motion") is { } wave && plugin.Actions.EmoteOf("/nosuch") is null,
            ""
        );
        plugin.Outbox.Send("/wave", Target.Say);
        Frames(2);
        Ok("and emotes", config.EmoteUse.ContainsKey("/wave"), string.Join(",", config.EmoteUse.Keys));
        var picker = input.GetType().GetField("picker", Any)!.GetValue(input)!;
        ((Murmur.UI.Picker)picker).Open();
        Frames(12);
        Ok("what you use most is in front", See().Contains("Oftenused"), See());
        Shot("62-often");
        var head = LineOf("Oftenused");
        ClickOn(head.X + 15, head.Y + 38, 1);
        Frames(6);
        Ok(
            "a right-click keeps one there",
            config.EmojiKept is ["pizza"] && See().Contains("Favourites"),
            string.Join(",", config.EmojiKept)
        );
        Shot("62b-favourites");
        Pick("Emotes");
        Shot("62c-emotes");
        Ok("emotes have it too", See() is var em && em.Contains("Oftenused") && em.Contains("Allemotes"), em);
        Press(ImGuiKey.Escape);
        Frames(4);

        var (state, unlocked) = (OtherPlugins.State, GameActions.Unlocked);
        GameActions.Unlocked = e => e.Command is not ("/battlestance" or "/victory" or "/bstance" or "/vpose");
        var battle = plugin.Actions.Emotes().First(e => !GameActions.Unlocked(e));
        void Emotes()
        {
            ((Murmur.UI.Picker)picker).Open();
            Frames(6);
            Pick("Emotes");
            foreach (var ch in battle.Name)
                ImGui.GetIO().AddInputCharacter(ch);
            Frames(6);
        }
        OtherPlugins.State = n => PluginState.Missing;
        Emotes();
        Ok("an emote you don't have isn't in the list", See().Contains("Noemotesmatch"), See());
        Press(ImGuiKey.Escape);
        Frames(4);
        OtherPlugins.State = n => n == OtherPlugins.BypassEmote ? PluginState.On : PluginState.Missing;
        Emotes();
        var line = LineOf(battle.Command);
        ImGui.GetIO().AddMousePosEvent(line.X, line.Y + 6);
        Frames(3);
        Ok("with Bypass Emote it is, and says so", See().Contains("WithBypassEmote"), See());
        Shot("62d-bypass-menu");
        Press(ImGuiKey.Escape);
        Frames(4);
        Fresh(Convs.Near);
        Type(battle.Command[..^2]);
        Frames(4);
        Ok("so does the suggestion", See().Contains("BypassEmote"), See());
        Shot("62e-bypass-suggestion");
        Fresh(Convs.Near);
        Type("/danc");
        Frames(4);
        Ok("but not for one you have", See().Contains("/dance") && !See().Contains("BypassEmote"), See());
        (OtherPlugins.State, GameActions.Unlocked) = (state, unlocked);
        TestModdedEmotes((Murmur.UI.Picker)picker);

        Fresh(Convs.Near);
        plugin.Store.Clear();
        Frames(2);
        Say(XivChatType.Say, Hale, ":pizza: :cat:");
        Say(XivChatType.Say, Hale, "with words :pizza:");
        Say(XivChatType.Say, "Wren Halloway", ":pizza:");
        Say(XivChatType.Say, Juno, ":pizza: :pizza: :pizza: :pizza: :pizza: :pizza: :pizza: :pizza: :pizza:");
        Frames(8);
        Shot("63-big");
        var stream = w.GetType().GetField("stream", Any)!.GetValue(w)!;
        List<float> Tall()
        {
            var found = new List<float>();
            foreach (var b in (System.Collections.IEnumerable)stream.GetType().GetField("blocks", Any)!.GetValue(stream)!)
            foreach (var l in (System.Collections.IEnumerable)b.GetType().GetField("Lines", Any)!.GetValue(b)!)
                found.Add(((System.Numerics.Vector2)l.GetType().GetField("Size", Any)!.GetValue(l)!).Y);
            return found;
        }
        Ok(
            "only messages of a few emoji are large",
            Tall() is [var a, var b2, var c, var d] && a > b2 * 1.8f && c == a && d == b2,
            string.Join(",", Tall())
        );
        config.BigEmoji = false;
        plugin.Save();
        Frames(3);
        Ok("off is off", Tall().Distinct().Count() == 1, string.Join(",", Tall()));
        config.BigEmoji = true;
        plugin.Save();

        plugin.Store.Clear();
        Frames(2);
        Say(XivChatType.Say, Hale, "before it");
        Say(XivChatType.Say, Juno, "me too");
        Say(XivChatType.TellIncoming, Juno, "from juno");
        Say(XivChatType.TellIncoming, Hale, "psst");
        Frames(4);
        Ok("the last teller is known", plugin.Actions.ReplyTo()?.Name == Hale);
        w.OpenPlayer(Hale, here);
        Frames(5);
        var menu = LineOf("Mute");
        ClickOn(menu.X + 6, menu.Y + 9);
        Frames(30);
        Shot("64-mute-menu");
        Pick("Foranhour");
        Settle();
        Ok(
            "they are gone",
            plugin.Mutes.Has(Hale, here) && See() is var quiet && !quiet.Contains("beforeit") && quiet.Contains("metoo"),
            See()
        );
        Shot("64b-muted");
        Ok("their tab too", !((IEnumerable<string>)w.GetType().GetMethod("Rail", Any)!.Invoke(w, null)!).Contains(Convs.Tell(Hale, here)));
        var up = plugin.Previews.Up + plugin.Previews.Waiting;
        Say(XivChatType.TellIncoming, Hale, "hello?");
        Say(XivChatType.Say, Hale, "anyone");
        Frames(4);
        Ok(
            "nothing new from them shows or counts",
            !See().Contains("anyone")
                && !See().Contains("hello")
                && plugin.Previews.Up + plugin.Previews.Waiting <= up
                && plugin.Store.Unread(Convs.Tell(Hale, here)) == 0,
            See()
        );
        Ok("/r answers someone else", plugin.Actions.ReplyTo()?.Name == Juno, plugin.Actions.ReplyTo());
        w.ShowOnly(Hale, here);
        Ok("looking them up still works", See().Contains("anyone"), See());
        w.Search.Close();
        Frames(2);
        w.GetType().GetField("popup", Any)!.SetValue(w, "people");
        Frames(4);
        Shot("64c-people");
        Pick("HaleWinter,");
        Ok("undone, it is all there", !plugin.Mutes.Has(Hale, here) && See().Contains("anyone") && See().Contains("beforeit"), See());
        plugin.Mute(Hale, here, TimeSpan.FromHours(1));
        config.Muted[0].Until = DateTime.Now;
        Tick();
        Ok("it ends by itself", config.Muted.Count == 0 && See().Contains("anyone"));

        plugin.Previews.Drop(_ => true);
        Settle(4);
        plugin.Store.Clear();
        Murmur.UI.Theme.Assigned.Forget();
        config.NamePlaces.Clear();
        string[] first = ["Hale", "Juno", "Miri", "Corin", "Sela", "Wilm", "Tarn", "Isolde", "Bram", "Edda", "Fenn", "Greta"];
        foreach (var n in first)
            Say(XivChatType.Say, n + " Winter", "is this colour mine?");
        Tick();
        Frames(4);
        Shot("67-names");
        Ok("twelve people, twelve colours", first.Select(n => plugin.Theme.NameColour(n + " Winter")).Distinct().Count() == 12);
        var was = first.Select(n => plugin.Theme.NameColour(n + " Winter")).ToList();
        foreach (var n in first.Reverse())
            Say(XivChatType.Say, n + " Winter", "still?");
        Ok("and they keep them", first.Select(n => plugin.Theme.NameColour(n + " Winter")).SequenceEqual(was));
        foreach (var theme in new[] { "Smoke", "Paper" })
        {
            config.Theme = theme;
            plugin.Save();
            Frames(4);
            Shot("67-names-" + theme);
        }
        config.Theme = "Plum";
        plugin.Save();
        w.OpenPlayer("Hale Winter", here);
        Frames(5);
        Inside("More");
        var colours = LineOf("Namecolour");
        ClickOn(colours.X + 6, colours.Y + 9);
        Frames(30);
        Shot("67b-pick");
        Press(ImGuiKey.Escape);
        Press(ImGuiKey.Escape);
        Frames(4);

        Ok(
            "online states",
            Online.FromState(0) == Presence.Offline
                && Online.FromState(1024) == Presence.Offline
                && Online.FromState(1ul << 47) == Presence.Online
                && Online.FromState((1ul << 47) | (1ul << 17)) == Presence.Away
        );
        plugin.Store.Clear();
        plugin.People.ReadFriends = () => [(Miri, world), (Hale, here), (Juno, here)];
        var asks = 0;
        var states = new Dictionary<string, Presence>
        {
            [Miri] = Presence.Offline,
            [Hale] = Presence.Away,
            [Juno] = Presence.Online,
        };
        plugin.Online.Ask = () =>
        {
            asks++;
            return true;
        };
        plugin.Online.Read = () => states.Select(s => (s.Key, s.Key == Miri ? world : here, s.Value));
        plugin.Online.Clear();
        plugin.People.Refresh();
        Tick();
        Say(XivChatType.TellOutgoing, Hale, "a");
        Say(XivChatType.TellOutgoing, Juno, "b");
        Say(XivChatType.TellOutgoing, Miri, "c", 56);
        Say(XivChatType.TellIncoming, "Corin Bly", "d");
        plugin.Online.Clear();
        Tick();
        Ok(
            "the list is read",
            plugin.Online.Of(Miri, world).Is == Presence.Offline
                && plugin.Online.Of(Hale, here).Is == Presence.Away
                && !plugin.Online.Of(Hale, here).Fresh
                && plugin.Online.Of("Corin Bly", here).Is == Presence.Unknown
        );
        w.Open(Convs.Home);
        w.Open(tell);
        Ok("opening a tell looks again", asks == 1, asks);
        plugin.Online.Clear();
        config.OnlineDots = false;
        w.Input.Focus();
        Frames(6);
        w.Open(Convs.Home);
        w.Open(tell);
        Ok("nothing is asked while it's off", asks == 1, asks);
        config.OnlineDots = true;
        w.Open(Convs.Home);
        w.Open(tell);
        (asks, _) = (1, asks);
        w.Open(Convs.Tell(Juno, here));
        Ok("but not twice a minute", asks == 1, asks);
        w.Open(Convs.Tell("Corin Bly", here));
        Set(plugin.Online, "asked", default(DateTime));
        w.Open(Convs.Home);
        w.Open(Convs.Tell("Corin Bly", here));
        Ok("nor for strangers", asks == 1, asks);
        Set(plugin.Online, "asked", DateTime.UtcNow.AddSeconds(-4));
        Tick();
        Ok("then it is fresh", plugin.Online.Of(Hale, here).Fresh);
        Frames(4);
        Shot("65-dots");
        Say(XivChatType.TellIncoming, Miri, "back", 56);
        Ok("a tell means they're there", plugin.Online.Of(Miri, world).Is == Presence.Online);
        w.Open(tell);
        w.Focus(null, "");
        Frames(3);
        Clear();
        Type("bye");
        Enter();
        GameLog(50);
        Ok("one that can't be sent means they're not", plugin.Online.Of(Miri, world).Is == Presence.Offline, plugin.Online.Of(Miri, world));
        states.Remove(Hale);
        Tick();
        Ok("a list still coming in forgets nobody", plugin.Online.Of(Hale, here).Is == Presence.Away);
        plugin.People.ReadFriends = () => [(Miri, world)];
        plugin.People.Refresh();
        Ok("nor do the friend icons blink", plugin.People.IsFriend(Hale, here));
        Set(plugin.People, "Settle", TimeSpan.Zero);
        plugin.People.Refresh();
        Ok("someone really gone does go", !plugin.People.IsFriend(Hale, here) && plugin.People.IsFriend(Miri, world));
        Clear();
        w.Open(Convs.Home);
        plugin.Settings.IsOpen = true;
        Frames(4);
        SettingsPage("Previews");
        Shot("66-settings");
        plugin.Settings.IsOpen = false;
        Frames(2);
        TestMoodles();
        TestNames();
    }
}
