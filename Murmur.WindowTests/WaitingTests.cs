using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void Away() => ImGui.GetIO().AddMousePosEvent(850, 540);

    private void TestWaiting()
    {
        TestCalm();
        TestHeldPills();
        TestFavourites();
        TestUnanswered();
        TestCatchUp();
        TestLayouts();
        TestOwnPluginTab();
        TestSilentEmotes();
        TestArrowClicks();
        TestColouredWords();
    }

    // Other plugins colour words with the game's own codes before Murmur gets the message.
    private void TestColouredWords()
    {
        plugin.Window.Open(Convs.Near);
        var line = new Lumina.Text.SeStringBuilder()
            .Append("is the ")
            .PushColorBgra(0xFFFF2020)
            .Append("kettle")
            .PopColor()
            .Append(" and the ")
            .PushEdgeColorBgra(0xFF20FF20)
            .Append("teapot")
            .PopEdgeColor()
            .Append(" on?");
        Say(XivChatType.Say, "Juno Farrow", Dalamud.Game.Text.SeStringHandling.SeString.Parse(line.ToArray()));
        Frames(4);
        Shot("r2-coloured-words");
        var m = plugin.Store.Get(Convs.Near)[^1];
        Ok("coloured words: read as one line", m.Text == "is the kettle and the teapot on?", m.Text);
        Ok(
            "coloured words: and keep their colour",
            m.Body.AsSpan().IndexOf(new byte[] { 2, 0x13 }) > 0 && m.Body.AsSpan().IndexOf(new byte[] { 2, 0x14 }) > 0
        );
        plugin.Window.Open(Convs.Home);
        Frames(3);
    }

    private void TestCalm()
    {
        var (config, w, fight) = (plugin.Config, plugin.Window, true);
        var before = plugin.Busy;
        plugin.Busy = () => fight;
        w.Open(Convs.Home);
        Away();
        Frames(3);
        Say(XivChatType.TellIncoming, "Sela Marsh", "are you free?");
        Frames(3);
        var there = plugin.Store.Tells.First(t => t.Contains("Sela Marsh"));
        Ok("calm: a tell doesn't flash in a fight, but counts", !plugin.Flashes(there) && plugin.Unseen(there) > 0, plugin.Unseen(there));
        typeof(ChatWindow).GetMethod("Tuck", Any)!.Invoke(w, []);
        Frames(30);
        Ok("calm: nor does the minimised button", !plugin.AnyFlashes());
        fight = false;
        Frames(3);
        Ok("calm: it does once that is over", plugin.Flashes(there) && plugin.AnyFlashes());
        Bright();
        Shot("q0-minimised-flash");
        fight = true;
        config.CalmFlash = false;
        Ok("calm: or right away, if you want", plugin.Flashes(there));
        config.CalmFlash = true;
        plugin.Busy = before;
        w.Untuck();
        Frames(20);
        w.Open(there);
        Frames(3);
        w.Open(Convs.Home);
        Frames(3);
    }

    private void TestHeldPills()
    {
        var (c, w, p, fight) = (plugin.Config, plugin.Window, plugin.Previews, true);
        var (before, clockWas, clock) = (plugin.Busy, p.Now, DateTime.Now);
        plugin.Busy = () => fight;
        p.Now = () => clock;
        void Wait(double s)
        {
            for (var i = 0; i < s * 20; i++)
            {
                clock = clock.AddSeconds(0.05);
                Frames(1);
            }
        }
        void Clear()
        {
            p.Drop((ChatMessage _) => true);
            Frames(2);
        }
        w.Open(Convs.Novice);
        Away();
        Clear();
        Say(XivChatType.FreeCompany, "Tam Reed", "right away");
        Wait(1);
        Ok("held pills: off until you turn it on", p is { Up: 1, Waiting: 0 }, (p.Up, p.Waiting));
        c.CalmPreviews = true;
        Say(XivChatType.FreeCompany, "Tam Reed", "and more");
        Say(XivChatType.Party, "Hale Winter", "later");
        Say(XivChatType.TellIncoming, "Sela Marsh", "a tell comes through");
        Wait(1);
        Ok("held pills: only the tell shows in a fight", p is { Up: 1, Waiting: 0 }, (p.Up, p.Waiting));
        c.CalmTells = true;
        Say(XivChatType.TellIncoming, "Sela Marsh", "or not");
        Wait(1);
        Ok("held pills: tells too, if you want", p is { Up: 0, Waiting: 0 }, (p.Up, p.Waiting));
        Wait(7 * 60);
        fight = false;
        Wait(1);
        Ok("held pills: all there after a long fight", p.Up == 3, (p.Up, p.Waiting));
        Shot("q0-held-pills");
        fight = true;
        Wait(1);
        Ok("held pills: what is showing stays", p.Up == 3, p.Up);
        Wait(c.PreviewSeconds);
        Ok("held pills: and runs out as usual", p.Up == 0, p.Up);
        (c.CalmPreviews, c.CalmTells, plugin.Busy, p.Now) = (false, false, before, clockWas);
        Clear();
        w.Open(Convs.Home);
        Frames(3);
    }

    private void TestFavourites()
    {
        var (config, w) = (plugin.Config, plugin.Window);
        w.Open(Convs.Home);
        Away();
        Say(XivChatType.FreeCompany, "Tam Reed", "just talking");
        Frames(3);
        Ok("favourites: nobody is one at first", !plugin.Flashes(Convs.Company));
        w.OpenPlayer("Tam Reed", "Gilgamesh");
        Frames(4);
        Shot("q1-player-menu");
        var add = LineOf("Addtofavourites");
        ClickOn(add.X + 8, add.Y + 5);
        Frames(4);
        Ok(
            "favourites: from the menu",
            config.Favourites.Count == 1 && config.Favourites[0].StartsWith("Tam Reed@"),
            string.Join(",", config.Favourites)
        );
        var world = Alts.Split(config.Favourites.FirstOrDefault() ?? "").World;
        w.Open(Convs.Company);
        Frames(2);
        w.Open(Convs.Home);
        Away();
        Say(XivChatType.FreeCompany, "Hazel Frost", "someone else");
        Frames(3);
        Ok("favourites: others still don't flash", !plugin.Flashes(Convs.Company));
        plugin.SetFavourite("Tam Reed", plugin.Store.Get(Convs.Company).Last(m => m.Name == "Tam Reed").World, true);
        Say(XivChatType.FreeCompany, "Tam Reed", "look at this");
        Frames(3);
        Ok("favourites: they do", plugin.Flashes(Convs.Company) && !plugin.Flashes(Convs.Home), world);
        config.HiddenTabs.Add(Convs.Company);
        Ok("favourites: Home stands in for a hidden tab", plugin.Flashes(Convs.Home) == plugin.Store.InHome(Convs.Company));
        config.HiddenTabs.Remove(Convs.Company);
        w.Open(Convs.Company);
        Frames(2);
        Ok("favourites: until you look", !plugin.Flashes(Convs.Company));
        plugin.Settings.IsOpen = true;
        Frames(3);
        SettingsPage("Favourites");
        Shot("q2-favourites-settings");
        plugin.Settings.IsOpen = false;
        foreach (var key in config.Favourites.ToList())
            plugin.SetFavourite(Alts.Split(key).Name, Alts.Split(key).World, false);
        Ok("favourites: and can be removed", config.Favourites.Count == 0);
        w.Open(Convs.Home);
        Frames(3);
    }

    private void TestUnanswered()
    {
        var (config, w) = (plugin.Config, plugin.Window);
        w.Open(Convs.Home);
        Away();
        Say(XivChatType.TellIncoming, "Nell Ashby", "want to come?");
        Frames(3);
        var tell = plugin.Store.Tells.First(t => t.Contains("Nell Ashby"));
        Ok("unanswered: not while it is new", !plugin.Unanswered(tell));
        w.Open(tell);
        Frames(3);
        w.Open(Convs.Home);
        Frames(3);
        Ok("unanswered: marked once it is read", plugin.Unanswered(tell));
        Shot("q3-unanswered");
        Say(XivChatType.TellOutgoing, "Nell Ashby", "yes!");
        Frames(3);
        Ok("unanswered: gone with an answer", !plugin.Unanswered(tell));
        Say(XivChatType.TellIncoming, "Nell Ashby", "see you there");
        w.Open(tell);
        Frames(3);
        w.Open(Convs.Home);
        Frames(2);
        Ok("unanswered: back with the next one", plugin.Unanswered(tell));
        plugin.NeedsNoAnswer(tell);
        Ok("unanswered: unless it needs none", !plugin.Unanswered(tell));
        config.NoAnswer.Clear();
        config.MarkUnanswered = false;
        Ok("unanswered: can be turned off", !plugin.Unanswered(tell));
        config.MarkUnanswered = true;
    }

    private void TestCatchUp()
    {
        var w = plugin.Window;
        var (away, read, input) = (false, plugin.Standing.Read, plugin.Absence.LastInput);
        var seen = DateTime.Now;
        plugin.Standing.Read = () => new Standing.State(away, false, false);
        plugin.Absence.LastInput = () => seen;
        w.Open(Convs.Home);
        Away();
        Pause();
        Say(XivChatType.TellIncoming, "Miri Ashdown", "too early to count");
        Thread.Sleep(20);
        seen = DateTime.Now;
        Say(XivChatType.TellIncoming, "Hale Winter", "you there?");
        away = true;
        Pause();
        Say(XivChatType.TellIncoming, "Hale Winter", "guess not");
        Say(XivChatType.TellIncoming, "Juno Farrow", "answered from afar");
        Say(XivChatType.TellOutgoing, "Juno Farrow", "hi");
        Say(XivChatType.Party, "Corin Bly", "Wren, are you coming?");
        Pause();
        Ok("catch-up: nothing while away", plugin.CatchUp.Rows.Count == 0);
        away = false;
        Pause();
        var rows = plugin.CatchUp.Rows;
        Shot("q4-catch-up");
        Ok(
            "catch-up: who wrote since you were last there",
            rows.Count == 2 && rows[0] is { Count: 2, First.Text: "you there?" } && rows[1].Last.Name == "Corin Bly",
            string.Join(" | ", rows.Select(r => $"{r.Last.Name} {r.Count}"))
        );
        Ok("catch-up: on screen", Paint.Letters().Contains("Whileyouwereaway"), Paint.Letters());
        var at = LineOf("HaleWinter+1");
        ClickOn(at.X + 6, at.Y + 5);
        Frames(4);
        Ok(
            "catch-up: a click goes there",
            (w.View.Contains("Hale Winter") || plugin.IsPopped(rows.Count > 0 ? w.View : "")) && plugin.CatchUp.Rows.Count == 1,
            w.View
        );
        plugin.CatchUp.Dismiss();
        Frames(3);
        Ok("catch-up: and it goes away", !Paint.Letters().Contains("Whileyouwereaway"));
        (plugin.Standing.Read, plugin.Absence.LastInput) = (read, input);
        w.Open(Convs.Home);
        Pause();

        void Pause()
        {
            Thread.Sleep(550);
            Frames(3);
        }
    }

    private void TestLayouts()
    {
        var (config, w) = (plugin.Config, plugin.Window);
        foreach (var p in config.Popouts.ToList())
            w.TogglePop(p);
        Frames(4);
        w.TogglePop(Convs.Party);
        Frames(4);
        w.TogglePop(Convs.Company);
        Frames(4);
        var party = Pop(Convs.Party);
        party.Place(new Vector2(500, 300), new Vector2(260, 160));
        Frames(4);
        plugin.SaveLayout("Raids");
        w.TogglePop(Convs.Company);
        Frames(4);
        Pop(Convs.Party).Place(new Vector2(430, 20), new Vector2(200, 130));
        Frames(4);
        plugin.SaveLayout("Quiet");
        Ok("layouts: saved", config.Layouts.Count == 2 && config.Popouts.Count == 1);
        plugin.UseLayout("raids");
        Frames(6);
        var now = Pop(Convs.Party);
        Shot("q5-layout");
        Ok(
            "layouts: back with the popouts where they were",
            config.Popouts.Count == 2 && Vector2.Distance(now.At, new Vector2(500, 300)) < 2 && Math.Abs(now.DrawnSize.X - 260) < 2,
            $"{string.Join(",", config.Popouts)} {now.At} {now.DrawnSize}"
        );
        plugin.UseLayout("Quiet");
        Frames(6);
        Ok(
            "layouts: and the other one",
            config.Popouts is [Convs.Party] && Vector2.Distance(Pop(Convs.Party).At, new Vector2(430, 20)) < 2
        );
        Ok("layouts: an unknown name does nothing", !plugin.UseLayout("Nope") && config.Popouts.Count == 1);
        plugin.Settings.IsOpen = true;
        Frames(3);
        SettingsPage("Popouts");
        ImGui.GetIO().AddMousePosEvent(500, 300);
        Frames(2);
        for (var i = 0; i < 6; i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, -30);
            Frames(2);
        }
        Shot("q6-layout-settings");
        Ok("layouts: in the settings", Paint.Letters().Contains("Savecurrentlayout") && Paint.Letters().Contains("Raids"), Paint.Letters());
        plugin.Settings.IsOpen = false;
        config.Layouts.Clear();
        w.TogglePop(Convs.Party);
        Frames(4);

        PanelWindow Pop(string conv) => windows.Windows.OfType<PanelWindow>().First(p => p.Dock.Find(conv) is not null);
    }

    private void TestOwnPluginTab()
    {
        var (config, w) = (plugin.Config, plugin.Window);
        var on = ((Fake)(object)Murmur.Svc.Interface).On;
        var before = on["get_InstalledPlugins"];
        var opened = 0;
        var quill = Installed("Quillwork", "Quill & Work", "1.0.0.0");
        var its = ((Fake)(object)quill).On;
        its["get_IsLoaded"] = _ => true;
        its["get_HasConfigUi"] = _ => true;
        its["OpenConfigUi"] = _ =>
        {
            opened++;
            return null;
        };
        var all = new[] { quill };
        on["get_InstalledPlugins"] = _ => all;
        plugin.PluginTags.GetType().GetField("read", Any)!.SetValue(plugin.PluginTags, default(DateTime));

        config.Previews = false;
        w.Open(Convs.Alerts);
        Say(XivChatType.Debug, "", "[Quill & Work] Someone is at the door");
        Say(XivChatType.Debug, "", "[Somebody Else] unrelated");
        Frames(4);
        Menu("Someoneisatthedoor");
        Shot("q7-plugin-menu");
        Inside("Quill&Work");
        var open = LineOf("Open");
        ClickOn(open.X + 8, open.Y + 5);
        Frames(4);
        Ok("own tab: opens the plugin's settings", opened == 1, opened);
        Menu("Someoneisatthedoor");
        Inside("Quill&Work");
        var give = LineOf("Giveititsowntab");
        ClickOn(give.X + 8, give.Y + 5);
        Frames(6);
        var tab = config.Tabs.Find(t => t.Name == "Quill & Work");
        Shot("q8-plugin-tab");
        Ok("own tab: made and opened", tab is not null && w.View == tab.Id && Paint.Letters().Contains("Someoneisatthedoor"), w.View);
        w.Open(Convs.Alerts);
        Say(XivChatType.Debug, "", "[Quillwork] Under its other name");
        Say(XivChatType.Debug, "", "[Somebody Else] again");
        Frames(4);
        Ok(
            "own tab: no longer in Alerts",
            !Paint.Letters().Contains("atthedoor")
                && !Paint.Letters().Contains("othername")
                && Paint.Letters().Contains("[SomebodyElse]again")
        );
        Ok("own tab: and counted there", tab is not null && plugin.Store.Unread(tab.Id) == 1 && plugin.Store.Unread(Convs.Alerts) == 0);
        w.GoTo(plugin.Store.Written().Last(m => m.Text.Contains("other name")));
        Frames(3);
        Ok("own tab: going to a message goes there", w.View == tab?.Id);
        config.Tabs.RemoveAll(t => t == tab);
        plugin.TabsChanged();
        w.Open(Convs.Alerts);
        Frames(4);
        Ok("own tab: back in Alerts without it", Paint.Letters().Contains("atthedoor"));

        config.Previews = true;
        on["get_InstalledPlugins"] = before;
        plugin.PluginTags.GetType().GetField("read", Any)!.SetValue(plugin.PluginTags, default(DateTime));
        w.Open(Convs.Home);
        Frames(3);

        void Menu(string letters)
        {
            var line = LineOf(letters);
            ClickOn(line.X + 40, line.Y + 6, 1);
            Frames(4);
        }
    }

    private void TestSilentEmotes()
    {
        var (back, now, real) = (plugin.EmoteBack, DateTime.Now, plugin.EmoteBack.Now);
        back.Now = () => now;
        var wave = plugin.Actions.Emotes().First(e => e.Command == "/wave").Id;
        plugin.Window.Open(Convs.Near);
        var count = plugin.Store.Get(Convs.Near).Count;
        back.AtMe(new("Hazel Frost"), "Gilgamesh", wave);
        Frames(2);
        Ok("silent emote: waits for the game to report it", plugin.Store.Get(Convs.Near).Count == count);
        now = now.AddSeconds(2);
        Frames(4);
        Shot("q9-silent-emote");
        var line = plugin.Store.Get(Convs.Near)[^1];
        Ok("silent emote: a line of its own", line.Text == "Hazel Frost waves to you.", line.Text);
        Ok("silent emote: with the button", back.For(line)?.Command == "/wave");
        Ok("silent emote: marked as hidden", line.Silent);
        Say(XivChatType.StandardEmote, "Hazel Frost", "Hazel Frost waves to you.");
        Frames(4);
        Shot("q9-silent-and-not");
        Ok("silent emote: apart from an ordinary one", Count(Paint.Letters(), "HazelFrostwavestoyou.") == 2, Paint.Letters());
        count = plugin.Store.Get(Convs.Near).Count;
        back.AtMe(new("Hazel Frost"), "Gilgamesh", wave);
        now = now.AddSeconds(2);
        Frames(3);
        Ok("silent emote: not again and again", plugin.Store.Get(Convs.Near).Count == count);
        now = now.AddSeconds(20);
        back.AtMe(new("Nell Ashby"), "Gilgamesh", wave);
        Say(XivChatType.StandardEmote, "Nell Ashby", "Nell Ashby waves to you.");
        now = now.AddSeconds(2);
        Frames(3);
        Ok("silent emote: only one line with a message", plugin.Store.Get(Convs.Near).Count == count + 1);
        now = now.AddSeconds(20);
        Say(XivChatType.StandardEmote, "Nell Ashby", "Nell Ashby waves to you.");
        back.AtMe(new("Nell Ashby"), "Gilgamesh", wave);
        now = now.AddSeconds(2);
        Frames(3);
        Ok("silent emote: also when that comes first", plugin.Store.Get(Convs.Near).Count == count + 2);
        now = now.AddSeconds(20);
        plugin.Config.SilentEmotes = false;
        back.AtMe(new("Tam Reed"), "Gilgamesh", wave);
        now = now.AddSeconds(2);
        Frames(3);
        Ok("silent emote: none when switched off", plugin.Store.Get(Convs.Near).Count == count + 2);
        plugin.Config.SilentEmotes = true;

        // Every emote that asks for it, as the game fills it in for a man and for a woman.
        string As(bool woman)
        {
            now = now.AddSeconds(20);
            back.AtMe(new("Hazel Frost", woman), "Gilgamesh", plugin.Actions.Emotes().First(e => e.Command == "/tomescroll").Id);
            now = now.AddSeconds(2);
            Frames(3);
            return plugin.Store.Get(Convs.Near)[^1].Text;
        }
        var (she, he) = (As(true), As(false));
        Ok(
            "silent emote: her or his",
            she == "Hazel Frost ignores you and caresses her tomestone in search of succor."
                && he == "Hazel Frost ignores you and caresses his tomestone in search of succor.",
            she + " / " + he
        );
        var all = plugin
            .Actions.Emotes()
            .Select(e => Murmur.Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Emote>().GetRow(e.Id).LogMessageTargeted.ValueNullable?.Text)
            .OfType<Lumina.Text.ReadOnly.ReadOnlySeString>()
            .ToList();
        var words = (string text) => System.Text.RegularExpressions.Regex.Count(text, @"\b(his|him|himself)\b");
        var hers = all.Sum(l => words(Murmur.Text.EmoteText.AtYou(l, new("Hazel Frost", true), "Juno Farrow") ?? ""));
        var his = all.Sum(l => words(Murmur.Text.EmoteText.AtYou(l, new("Hazel Frost"), "Juno Farrow") ?? ""));
        Ok("silent emote: no his for a woman in any of them", hers == 0 && his > 10, $"{hers} {his} of {all.Count}");
        back.Now = real;
        plugin.Window.Open(Convs.Home);
        Frames(3);
    }

    private void TestArrowClicks()
    {
        var w = plugin.Window;
        foreach (var n in Enumerable.Range(0, 14))
            Say(XivChatType.TellIncoming, "Extra " + (char)('A' + n) + "row", "hi");
        w.Open(Convs.Home);
        Away();
        Frames(6);
        foreach (var t in plugin.Store.Tells.ToList())
        {
            plugin.Store.MarkRead(t);
            plugin.Unnoticed.Opened(t);
        }
        var last = ((IEnumerable<string>)typeof(ChatWindow).GetMethod("Rail", Any)!.Invoke(w, [])!).Last(Convs.IsTell);
        plugin.Store.MarkUnread(plugin.Store.Get(last)[^1]);
        Frames(3);
        Shot("r0-arrow-before");
        var bottom = w.At + new Vector2(18, w.Height - 38);
        ClickOn(bottom.X, bottom.Y);
        Frames(6);
        Shot("r1-arrow-after");
        Ok("arrow click: goes to the tell that waits", w.View == last, w.View);
        w.Open(Convs.Home);
        Frames(3);
        ClickOn(bottom.X, bottom.Y);
        Frames(4);
        Ok("arrow click: stays put when nothing waits", w.View == Convs.Home, w.View);
    }
}
