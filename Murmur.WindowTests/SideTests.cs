using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestSidePopouts()
    {
        const string Juno = "Juno Farrow",
            Sela = "Sela Marsh",
            Hale = "Hale Winter",
            Miri = "Miri Ashdown";
        var here = plugin.HomeWorld;
        var (w, c, side, panels) = (plugin.Window, plugin.Config, plugin.Side, plugin.Panels);
        plugin.Store.Clear();
        c.Popouts.Clear();
        plugin.SyncPopouts();
        side.Show("");
        w.Open(Convs.Home);
        c.Watchers = c.ZoneTab = true;
        var (readNear, readWatch, clock) = (plugin.Neighbours.Read, plugin.Watchers.Read, plugin.Watchers.Clock);
        var (time, looking) = (DateTime.Now, new List<(string, string)>());
        plugin.Watchers.Clock = () => time;
        plugin.Watchers.Read = _ => looking;
        plugin.Neighbours.Read = () => [new(Juno, here, 8.7f), new(Sela, here, 2.2f), new(Hale, here, 31)];
        Thread.Sleep(1100);
        Frames(4);
        string See()
        {
            Frames(3);
            return Paint.Letters();
        }
        void Drag(Vector2 from, Vector2 to)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 10; i++)
            {
                var at = Vector2.Lerp(from, to, i / 10f);
                io.AddMousePosEvent(at.X, at.Y);
                Frames(2);
            }
            io.AddMouseButtonEvent(0, false);
            Frames(5);
        }

        PanelWindow Of(string conv) => (PanelWindow)typeof(Panels).GetMethod("WindowOf", Any)!.Invoke(panels, [conv])!;
        var strip = side.Drawn;
        // The eye comes first, then the people.
        Drag(strip.At + new Vector2(12, 60), new Vector2(560, 300));
        Ok("side popout: dragging a side tab out makes a window", c.Popouts is [Convs.Around], string.Join(",", c.Popouts));
        var pop = Of(Convs.Around);
        ImGui.SetWindowPos("Murmur###MurmurPop" + pop.Dock.Id, new Vector2(520, 120));
        Frames(3);
        Shot("90-side-popout");
        var page = See();
        Ok("side popout: it has the list", page.Contains("SelaMarsh") && page.Contains("3playersaroundyou"), page);
        Ok("side popout: and its tab is gone", side.Drawn.Size.Y < strip.Size.Y - 20, (strip.Size, side.Drawn.Size));
        Ok("side popout: no text box", !panels.All[Convs.Around].Typing);
        w.TogglePop(Convs.Looking);
        Frames(4);
        Ok("side popout: with both out only the online list is left", side.DrawConditions());
        c.OnlineTab = false;
        Frames(2);
        Ok("side popout: without that, nothing is left at the side", !side.DrawConditions());
        c.OnlineTab = true;
        looking = [(Juno, here)];
        time = time.AddSeconds(1);
        Frames(3);
        Ok("side popout: who looks is listed there", See().Contains("1lookingatyou"), Paint.Letters());
        Ok("side popout: no bubble while the list is there", plugin.WatchPopup.Who.Count == 0);
        Of(Convs.Looking).Minimise();
        Frames(6);
        looking = [(Juno, here), (Miri, here)];
        time = time.AddSeconds(1);
        Frames(3);
        Thread.Sleep(250);
        Frames(3);
        Shot("90-side-small");
        Ok("side popout: minimised, a bubble says who", plugin.WatchPopup.Who is [{ Name: Miri }], plugin.WatchPopup.Who.Count);
        side.Show(SidePanel.Looking);
        Frames(6);
        Ok("side popout: opening it brings it back", !Of(Convs.Looking).Dock.Small);

        w.TogglePop(Convs.Looking);
        Frames(4);
        Ok("side popout: closing one puts the tab back", side.DrawConditions() && !c.Popouts.Contains(Convs.Looking));
        strip = side.Drawn;
        ImGui.SetWindowPos("Murmur###MurmurPop" + pop.Dock.Id, new Vector2(620, 160));
        Frames(3);
        Drag(pop.At + new Vector2(40, 12), strip.At + new Vector2(14, 26));
        Ok(
            "side popout: dropped on the side tabs it goes back",
            c.Popouts.Count == 0 && side.Tab == SidePanel.Zone,
            (c.Popouts.Count, side.Tab)
        );

        c.Popouts.AddRange([Convs.Around, Convs.Party]);
        plugin.SyncPopouts();
        Frames(3);
        Docks.Drop(c.Docks, c.Docks[1], c.Docks[0].Root, DockSide.Middle);
        plugin.SyncPopouts();
        Frames(4);
        Ok("side popout: shares a window with a chat", c.Docks.Count == 1 && c.Docks[0].Tabs().Count() == 2, c.Docks.Count);
        c.ZoneTab = false;
        Frames(3);
        Ok("side popout: gone with the tab switched off", !See().Contains("playersaroundyou") && panels.For(Convs.Around) is null);
        c.ZoneTab = true;
        c.Popouts.Clear();
        plugin.SyncPopouts();
        side.Show("");
        (plugin.Neighbours.Read, plugin.Watchers.Read, plugin.Watchers.Clock) = (readNear, readWatch, clock);
        ImGui.GetIO().AddMousePosEvent(800, 20);
        Frames(4);
    }

    private void TestMeant()
    {
        var w = plugin.Window;
        w.Open(Convs.Home);
        var was = ChatInput.NameFor;
        ChatInput.NameFor = s =>
            s switch
            {
                "<t>" => "Juno Farrow",
                "<me>" => plugin.PlayerName,
                _ => "",
            };
        string See()
        {
            Frames(3);
            return Paint.Letters();
        }

        w.Input.SetTarget(Target.Say);
        w.Input.SetText("look at <t> ", 12);
        w.Input.Focus();
        var page = See();
        Shot("91-meant");
        Ok("placeholders: who it is, above the box", page.Contains("<t>JunoFarrow"), page);
        w.Input.SetText("/pat <f> ", 9);
        Ok("placeholders: and when it is nobody", See().Contains("<f>nobody"), Paint.Letters());
        w.Input.SetText("hp is <hp> and 1 < 2 > 1 ", 25);
        Ok("placeholders: only for people", !See().Contains("nobody"), Paint.Letters());
        ChatInput.LinkFor = s => s == "<item>" ? "Grade 8 Tincture" : "";
        w.Input.SetText("anyone need <item> ", 19);
        Ok("placeholders: what is linked", See().Contains("<item>Grade8Tincture"), Paint.Letters());
        Shot("91-meant-item");
        w.Input.SetText("meet at <flag> ", 15);
        Ok("placeholders: and when nothing is", See().Contains("<flag>nothing"), Paint.Letters());
        ChatInput.LinkFor = _ => "";
        bool Twice(string text)
        {
            w.Input.SetText(text, text.Length);
            return Count(See(), "goodevening") == 2;
        }
        Ok("preview: not for plain words", !Twice("good evening"));
        Ok("preview: with an emoji", Twice("good evening :fox:"));
        plugin.Config.WritingPreview = Murmur.PreviewWhen.Always;
        Ok("preview: always, as an option", Twice("good evening"), Paint.Letters());
        Ok("preview: says that it is one", Paint.Letters().Contains("Preview"));
        Shot("91-preview-always");
        const string Long =
            "«Nice to meet you.» I'll be by the fountain with everyone else :fox: come and find us whenever you're ready, there is no hurry at all";
        w.Input.SetTarget(new Target(Chan.Party));
        w.Input.SetText(Long, Long.Length);
        See();
        Shot("91-preview-long");
        plugin.Config.Layout = Murmur.Layout.Rows;
        plugin.Save();
        See();
        Shot("91-preview-rows");
        plugin.Config.Layout = Murmur.Layout.Blocks;
        plugin.Save();
        w.Input.SetText("", 0);
        w.Input.SetTarget(Target.Say);
        Ok("preview: not of a command", !Twice("/sit good evening"));
        plugin.Config.WritingPreview = Murmur.PreviewWhen.Off;
        Ok("preview: or never", !Twice("good evening :fox:"));
        plugin.Config.WritingPreview = Murmur.PreviewWhen.Changed;
        w.Input.SetText("look at <t", 10);
        Frames(3);
        Shot("91-meant-list");
        Ok(
            "placeholders: the list says it too",
            See().Contains("JunoFarrow·Currenttarget") || Paint.Letters().Contains("JunoFarrow"),
            Paint.Letters()
        );
        plugin.Config.ShowMeant = false;
        w.Input.SetText("look at <t> ", 12);
        Ok("placeholders: can be turned off", !See().Contains("<t>Juno"), Paint.Letters());
        plugin.Config.ShowMeant = true;
        w.Input.SetText("", 0);
        ChatInput.NameFor = was;
        Frames(3);
    }

    private void TestTellSigns()
    {
        var (w, box, gone) = (plugin.Window, plugin.Outbox, new List<string>());
        var (submit, someone) = (box.Submit, box.PlayerFor);
        box.Submit = b => gone.Add(System.Text.Encoding.UTF8.GetString(b));
        box.PlayerFor = s => s == "<t>" ? new Target(Chan.Tell, 0, "Juno Farrow", "Gilgamesh") : null;
        Target Say(string line)
        {
            w.Open(Convs.Home);
            w.Input.SetTarget(Target.Say);
            Clear();
            Type(line);
            Frames(2);
            return w.Input.Target;
        }
        const string Juno = "/tell Juno Farrow@Gilgamesh ";

        Ok("tell <t>: a space after it picks them", Say("/tell <t> ").Prefix == Juno && Text() == "", w.Input.Target.Prefix + Text());
        Type("hello");
        Press(ImGuiKey.Enter);
        Frames(3);
        Ok("tell <t>: and what follows goes to them", gone.SequenceEqual([Juno + "hello"]), string.Join("|", gone));
        Ok("tell <t>: /t does too", Say("/t <t> ").Prefix == Juno, w.Input.Target.Prefix);
        Say("/tell <t>");
        Press(ImGuiKey.Enter);
        Frames(3);
        Ok("tell <t>: so does Enter", w.Input.Target.Prefix == Juno, w.Input.Target.Prefix + "|" + Text());

        gone.Clear();
        plugin.Config.SwitchAsTyped = false;
        Say("/tell <t> hello there");
        Press(ImGuiKey.Enter);
        Frames(3);
        Ok("tell <t>: in one go", gone.SequenceEqual([Juno + "hello there"]), string.Join("|", gone));
        gone.Clear();
        Say("/tell <f> hello");
        Press(ImGuiKey.Enter);
        Frames(3);
        Ok("tell <t>: nobody there, so nothing is sent", gone.Count == 0 && Text() == "/tell <f> hello", string.Join("|", gone) + Text());
        Ok("tell <t>: and it says why", Paint.Letters().Contains("<f>isn'taplayer"), Paint.Letters());
        Say("/tell <3> hello");
        Press(ImGuiKey.Enter);
        Frames(3);
        Ok("tell <t>: the game finds a party member far away", gone.SequenceEqual(["/tell <3> hello"]), string.Join("|", gone));
        plugin.Config.SwitchAsTyped = true;

        Say("/tell <");
        Ok("tell <t>: is suggested", Items().Any(s => s.Label == "<t>"), string.Join(" ", Items().Select(s => s.Label)));
        string Sent(string line, Target t)
        {
            gone.Clear();
            var problem = box.Send(line, t);
            Frames(2);
            return problem ?? string.Join("|", gone);
        }
        void Is(string what, string got, string wanted) => Ok("commands: " + what, got == wanted, got);

        Is("a tell from anywhere else", Sent("/tell <t> hi", Target.Say), Juno + "hi");
        Is("dice in the channel of the box", Sent("/dice 100", new(Chan.Party)), "/dice party 100");
        Is("dice without a number", Sent("/dice", new(Chan.CrossLinkshell, 2)), "/dice cwlinkshell2");
        Is("dice for the free company", Sent("/dice 6", new(Chan.FreeCompany)), "/dice freecompany 6");
        Is("dice that say where", Sent("/dice alliance 6", new(Chan.Party)), "/dice alliance 6");
        Is("dice where there are none", Sent("/dice 6", Target.Say), "/dice 6");
        Is("random as it is", Sent("/random 100", new(Chan.Party)), "/random 100");

        var shells = box.Shells;
        box.Shells = () => ["ls1", "ls3", "cw2"];
        Is("the linkshell being written in", Sent("/l hi", new(Chan.Linkshell, 3)), "/linkshell3 hi");
        Is("the last one after that", Sent("/linkshell hi", Target.Say), "/linkshell3 hi");
        Is("the only cross-world one", Sent("/cwl hi", Target.Say), "/cwlinkshell2 hi");
        Is("a numbered one as it is", Sent("/l1 hi", Target.Say), "/l1 hi");
        Is("which is the last one then", Sent("/l hi", Target.Say), "/linkshell1 hi");
        Is("/cwl switches as well", Say("/cwl ").Prefix, "/cwlinkshell2 ");
        box.Shells = shells;

        var (local, worldOf) = (CommandParser.Local, plugin.WorldOf);
        CommandParser.Local = new Dictionary<string, string>
        {
            ["flüstern"] = "t",
            ["gr"] = "p",
            ["wkk2"] = "cwl2",
            ["zufall"] = "dice",
        };
        Is("German: a channel", Say("/gr ").Prefix, "/party ");
        Is("German: a cross-world linkshell", Say("/wkk2 ").Prefix, "/cwlinkshell2 ");
        Is("German: a tell", Say("/flüstern <t> ").Prefix, Juno);
        Is("German: dice", Sent("/zufall 20", new(Chan.Party)), "/dice party 20");
        CommandParser.Local = local;
        plugin.WorldOf = _ => "Gilgamesh";
        Say("/tell Juno Farrow");
        Press(ImGuiKey.Enter);
        Frames(3);
        Is("a tell without a world", w.Input.Target.Prefix, Juno);
        plugin.WorldOf = worldOf;

        // Several lines go through the game's macro player, which can't fill these in.
        List<string> played = [];
        var play = plugin.Commands.Play;
        plugin.Commands.Play = lines => played = lines.ConvertAll(System.Text.Encoding.UTF8.GetString);
        var two = new CustomCommand { Name = "hailboth", Text = "/tell <t> hi\n/dice 20" };
        Ok("commands: an action with several lines", plugin.Commands.Run(two, new(Chan.Party)) is null, "");
        Frames(2);
        Is("has both filled in", string.Join("|", played), Juno + "hi|/dice party 20");
        two.Text = "/tell <f> hi\n/dice 20";
        played = [];
        Is("and stops when nobody is there", plugin.Commands.Run(two, new(Chan.Party)) ?? "", "<f> isn't a player right now.");
        Frames(2);
        Ok("commands: without playing any of it", played.Count == 0, played.Count);
        plugin.Commands.Play = play;
        w.Input.SetTarget(Target.Say);
        (box.Submit, box.PlayerFor) = (submit, someone);
        Clear();
    }

    private void TestStars()
    {
        const string Juno = "Juno Farrow";
        var (w, here) = (plugin.Window, plugin.HomeWorld);
        plugin.Store.Clear();
        w.Open(Convs.Home);
        Say(XivChatType.Say, Juno, "meet at the fountain");
        Say(XivChatType.Say, "Sela Marsh", "see you there");
        Frames(4);
        var at = LineOf("meetatthefountain");
        ClickOn(at.X + 8, at.Y + 8, 1);
        Inside("Keep");
        var item = LineOf("Starit");
        Shot("92-star-menu");
        ClickOn(item.X + 8, item.Y + 8);
        ImGui.GetIO().AddMousePosEvent(800, 20);
        Frames(4);
        Shot("92-star");
        Ok("star: from the menu of a message", plugin.Stars.Count == 1, plugin.Stars.Count);
        plugin.Config.Layout = plugin.Config.Layout == Murmur.Layout.Rows ? Murmur.Layout.Blocks : Murmur.Layout.Rows;
        plugin.Save();
        Frames(4);
        Shot("92-star-other-style");
        plugin.Config.Layout = plugin.Config.Layout == Murmur.Layout.Rows ? Murmur.Layout.Blocks : Murmur.Layout.Rows;
        plugin.Save();

        var logs = plugin.Logs;
        logs.OpenLogs();
        void Ready()
        {
            for (var i = 0; i < 200; i++)
            {
                Frames(2);
                if (!logs.Reading)
                    break;
                Thread.Sleep(5);
            }
            Frames(3);
        }
        Ready();
        ImGui.SetWindowPos("Chat logs###MurmurLogs", new Vector2(120, 60));
        Frames(3);
        logs.GetType().GetField("starred", Any)!.SetValue(logs, true);
        logs.GetType().GetMethod("Pick", Any)!.Invoke(logs, [default(Murmur.Store.Period), 0.0]);
        Ready();
        Shot("92-star-logs");
        Ok("star: the logs show only those", logs.Shown.Messages is [{ Text: "meet at the fountain" }], logs.Shown.Messages.Count);
        logs.GetType().GetMethod("ClearFilters", Any)!.Invoke(logs, []);
        logs.IsOpen = false;
        plugin.Stars.Set(plugin.Store.Get(Convs.Near), false);

        var time = DateTime.Now;
        plugin.Reminders.Clock = () => time;
        var (duty, was) = (true, w.InDuty);
        w.InDuty = () => duty;
        var (tellWindow, tell) = (plugin.Config.TellWindow, Convs.Tell(Juno, here));
        plugin.Config.TellWindow = false;
        Say(XivChatType.TellIncoming, Juno, "are you free later?");
        Frames(3);
        w.Open(tell);
        Frames(3);
        w.Open(Convs.Home);
        plugin.Unnoticed.Opened(tell);
        Frames(3);
        plugin.Reminders.Set(tell, TimeSpan.FromMinutes(10));
        Frames(3);
        Ok(
            "reminder: nothing yet",
            !plugin.Flashes(tell)
                && w.TabTip(tell).Contains(time.AddMinutes(10).Date == DateTime.Today ? "Reminder at" : "Reminder tomorrow"),
            w.TabTip(tell)
        );
        plugin.Store.HideTell(tell, DateTime.Now);
        time = time.AddMinutes(11);
        Frames(4);
        Shot("92-reminder");
        Ok(
            "reminder: the tab is back and flashes",
            plugin.Flashes(tell) && plugin.Store.Tells.Contains(tell) && plugin.Config.Reminders.Count == 0
        );
        Ok("reminder: it says who", Paint.Letters().Contains("YouwantedtoanswerJunoFarrow"), Paint.Letters());
        plugin.Previews.Silence("remind:" + tell);
        plugin.Unnoticed.Opened(tell);
        plugin.Reminders.Set(tell, null);
        Frames(3);
        Ok("reminder: not during the duty", plugin.Reminders.For(tell) is not null && !plugin.Flashes(tell));
        duty = false;
        Frames(3);
        Ok("reminder: but once it is over", plugin.Reminders.For(tell) is null && plugin.Flashes(tell));
        plugin.Previews.Silence("remind:" + tell);
        plugin.Reminders.Set(tell, TimeSpan.FromHours(1));
        Say(XivChatType.TellOutgoing, Juno, "yes, at nine");
        Frames(3);
        Ok("reminder: dropped once you answer", plugin.Reminders.For(tell) is null);
        w.InDuty = was;
        plugin.Config.TellWindow = tellWindow;
        plugin.Reminders.Clock = () => DateTime.Now;
        plugin.Store.Clear();
        w.Open(Convs.Home);
        Frames(3);
    }

    private void TestRightToLeft()
    {
        var w = plugin.Window;
        var (layout, typed) = (plugin.Config.Layout, w.Input.Text);
        foreach (var way in new[] { Murmur.Layout.Blocks, Murmur.Layout.Rows })
        {
            plugin.Config.Layout = way;
            plugin.Save();
            plugin.Store.Clear();
            w.Open(Convs.Home);
            Say(XivChatType.Say, "Juno Farrow", "שלום לכולם! מישהו רוצה לבוא איתי לטיול (קצר) אחרי השעה 21:30?");
            Say(XivChatType.Say, "Juno Farrow", "אני ליד ה-Aetheryte");
            Frames(8);
            Shot("94-right-to-left-first-" + way.ToString().ToLowerInvariant());
            Say(XivChatType.Say, "Sela Marsh", "مرحبا بالجميع، هل يريد أحد الذهاب إلى Limsa Lominsa معي الليلة؟");
            Say(XivChatType.Say, "Tam Reed", "سلام، من هم می‌آیم 😀 گپ بزنیم");
            Say(XivChatType.Say, "Wren Halloway", "כן, אני בא!");
            Say(XivChatType.Say, "Odile Pemberton", "hello שלום there");
            w.Input.SetText("שלום Juno, מה שלומך?", 5);
            Frames(8);
            Shot("94-right-to-left-" + way.ToString().ToLowerInvariant());
        }

        Ok("right to left: the text stays as written", plugin.Store.Get(Convs.Near).Any(m => m.Text == "כן, אני בא!"));
        plugin.Config.Layout = layout;
        plugin.Save();
        w.Input.SetText(typed, typed.Length);
        plugin.Store.Clear();
        w.Open(Convs.Home);
        Frames(3);
    }
}
