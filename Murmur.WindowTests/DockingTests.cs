using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private Action? alsoDraw;

    private void TestMinimising(PanelWindow pane, string open)
    {
        var (w, config) = (plugin.Window, plugin.Config);
        var (dock, full, spot) = (pane.Dock, pane.DrawnSize, pane.At);
        void Minimise()
        {
            ClickOn(pane.At.X + pane.DrawnSize.X - 59, pane.At.Y + 13);
            Frames(4);
        }
        void Bubble(int button = 0) => ClickOn(pane.At.X + 17, pane.At.Y + 25, button);
        Shot("c1-popout-tools");
        var tells = dock.Tabs().Count(Convs.IsTell);
        plugin.Store.MarkRead(open);
        Minimise();
        Shot("c2-minimised");
        Ok("minimise: a bubble is left where it was", dock.Small && pane.At == spot && pane.DrawnSize.X is > 38 and < 46, pane.DrawnSize);
        Thread.Sleep(520);
        plugin.Previews.Drop(_ => true);
        var name = Convs.ReplyTarget(open)!.Name;
        var before = dock.Tabs().Sum(plugin.Store.Unread);
        var clock = DateTime.Now;
        plugin.Previews.Now = () => clock;
        void Moment()
        {
            for (var i = 0; i < 6; i++)
            {
                clock = clock.AddSeconds(0.1);
                Frames(1);
            }
        }
        Say(XivChatType.TellIncoming, name, "are you around?");
        Moment();
        Shot("c3-minimised-tell");
        Ok("minimise: a tell counts on it and doesn't open it", dock.Small && dock.Tabs().Sum(plugin.Store.Unread) == before + 1);
        var bubbles = plugin.Previews.Spoken(dock.Id);
        Ok(
            "speech: a tell shows next to the button, not above the chat",
            plugin.Previews.Up == 0 && bubbles is [{ Message.Text: "are you around?" }] && Paint.Letters().Contains("areyouaround?"),
            $"{plugin.Previews.Up} {bubbles.Count}"
        );
        Say(XivChatType.TellIncoming, name, "or later?");
        Moment();
        Shot("c4-speech-more");
        Ok("speech: the next one takes its place", plugin.Previews.Spoken(dock.Id) is [{ Message.Text: "or later?", More: 1 }]);
        config.SpeechBubbles = false;
        Frames(3);
        Ok("speech: can be off", plugin.Previews.Spoken(dock.Id).Count == 0 && !Paint.Letters().Contains("orlater?"));
        Say(XivChatType.TellIncoming, name, "hello again");
        Frames(4);
        Ok("speech: then a tell shows above the chat", plugin.Previews.Up == 1, plugin.Previews.Up);
        config.SpeechBubbles = true;
        plugin.Previews.Drop(_ => true);
        dock.BubbleAt = new Vector2(W - 60, 300);
        pane.Place(dock.BubbleAt.Value, Murmur.UI.Bubble.Room);
        Frames(3);
        Say(XivChatType.TellIncoming, name, "at the other side");
        Moment();
        Shot("c5-speech-left");
        var said = Paint.Find("attheotherside") ?? new Vector2(-1);
        Ok("speech: to the left when there's no room at the right", said.X > 0 && said.X < pane.At.X, $"{said} {pane.At}");
        for (var i = 0; i < 40 && plugin.Previews.Spoken(dock.Id).Count > 0; i++)
        {
            clock = clock.AddSeconds(0.4);
            Frames(1);
        }
        Ok("speech: goes by itself", plugin.Previews.Spoken(dock.Id).Count == 0);
        plugin.Previews.Now = () => DateTime.UtcNow;
        dock.BubbleAt = null;
        pane.Place(spot, Murmur.UI.Bubble.Room);
        Frames(3);
        Bubble();
        Frames(5);
        Ok(
            "minimise: a click brings it back as it was",
            !dock.Small && pane.At == spot && Vector2.Distance(pane.DrawnSize, full) < 2 && dock.Tabs().Count(Convs.IsTell) == tells,
            pane.DrawnSize
        );
        Minimise();
        var io = ImGui.GetIO();
        io.AddMousePosEvent(pane.At.X + 17, pane.At.Y + 25);
        Frames(2);
        io.AddMouseButtonEvent(0, true);
        Frames(2);
        for (var i = 1; i <= 8; i++)
        {
            io.AddMousePosEvent(spot.X + 17 + (i * 5), spot.Y + 25 + (i * 3));
            Frames(1);
        }
        io.AddMouseButtonEvent(0, false);
        Frames(5);
        Ok("minimise: the bubble can be dragged", dock.Small && pane.At.X > spot.X + 25 && pane.At.Y > spot.Y + 12, pane.At - spot);
        w.Open(open);
        Frames(6);
        Ok("minimise: opening someone in it brings it back", !dock.Small && Vector2.Distance(pane.DrawnSize, full) < 2, pane.DrawnSize);
        Ok("minimise: where the window was, not the bubble", pane.At == spot, pane.At - spot);
        Minimise();
        Ok("minimise: and the bubble goes back to its own place", pane.At.X > spot.X + 25 && pane.At.Y > spot.Y + 12, pane.At - spot);
        Bubble();
        Frames(5);
        dock.BubbleAt = null;
        ImGui.SetWindowPos($"x###MurmurPop{dock.Id}", spot);
        Frames(3);

        config.Animate = true;
        ClickOn(pane.At.X + pane.DrawnSize.X - 59, pane.At.Y + 13);
        Ok("minimise: takes a moment when animated", !dock.Small);
        for (var i = 0; i < 30 && !dock.Small; i++)
            Frames(1);
        Ok("minimise: then it is a bubble", dock.Small);
        Bubble();
        Shot("c4-growing");
        Frames(20);
        config.Animate = false;
        Ok("minimise: and back", !dock.Small && Vector2.Distance(pane.DrawnSize, full) < 2, pane.DrawnSize);

        var search = plugin.Panels.All[open].Search;
        search.Start("around");
        Frames(4);
        Shot("c5-popout-search");
        Ok(
            "popouts: search looks in that chat only",
            Paint.Letters() is var page && page.Contains("areyouaround?") && page.Contains("Searchthischat") == false,
            Paint.Letters()
        );
        search.Close();
        plugin.Logs.OpenLogs(open);
        Frames(2);
        var who = plugin.Logs.GetType().GetField("who", Any)!.GetValue(plugin.Logs) as LogReader.Person;
        Ok("popouts: the logs open at that person", who?.Name == name, who);
        plugin.Logs.OpenLogs();
        Ok("popouts: and at everyone from the main window", plugin.Logs.GetType().GetField("who", Any)!.GetValue(plugin.Logs) is null);
        plugin.Logs.IsOpen = false;
        config.PopToolsFolded = false;
        Frames(3);
        Shot("c6-popout-all-tools");
        config.PopToolsFolded = true;
        Frames(3);
    }

    private void TestDocking()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Miri = "Miri Ashdown",
            Sela = "Sela Marsh";
        var (w, config, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        var io = ImGui.GetIO();
        List<string> Rail() => ((IEnumerable<string>)w.GetType().GetMethod("Rail", Any)!.Invoke(w, null)!).ToList();
        string Name(string id) => $"x###MurmurPop{id}";
        void Put(string id, float x, float y, float wide, float high)
        {
            ImGui.SetWindowPos(Name(id), new Vector2(x, y));
            ImGui.SetWindowSize(Name(id), new Vector2(wide, high));
            Frames(3);
        }
        Dock Of(string conv) => config.Docks.Single(d => d.Find(conv) is not null);
        string Look() => string.Join(" ", config.Docks.Select(d => d.Id + "=" + Tree(d.Root)));
        string Tree(DockPart p) =>
            p.IsSplit()
                ? $"({Tree(p.A!)}{(p.Down ? "/" : "|")}{Tree(p.B!)})"
                : string.Join("+", p.Tabs.Select(t => t == p.Open && p.Tabs.Count > 1 ? $"[{t}]" : t));
        void Drag(Vector2 from, Vector2 to, string? shot = null, bool drop = true)
        {
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 8; i++)
            {
                var p = Vector2.Lerp(from, to, i / 8f);
                io.AddMousePosEvent(p.X, p.Y);
                Frames(1);
            }
            Frames(3);
            if (shot is not null)
                Shot(shot);
            if (!drop)
                return;
            io.AddMouseButtonEvent(0, false);
            Frames(5);
        }

        plugin.Previews.Drop(_ => true);
        plugin.Store.Clear();
        config.Popouts.Clear();
        config.Docks.Clear();
        plugin.SyncPopouts();
        plugin.Settings.IsOpen = false;
        plugin.Side.Show("");
        w.Open(Convs.Home);
        Say(XivChatType.FreeCompany, Juno, "maps at nine");
        Say(XivChatType.Say, Miri, "evening all");
        Say(XivChatType.TellIncoming, Hale, "are you coming tonight?");
        Say(XivChatType.Party, Sela, "ready when you are");
        Frames(3);
        Ok("docking: all tabs are in the main window", Rail().Contains(Convs.Company) && Rail().Contains(Convs.Near));
        foreach (var c in new[] { Convs.Company, Convs.Near, Convs.Party })
            w.TogglePop(c);
        Frames(6);
        Put(Convs.Company, 460, 20, 200, 180);
        Put(Convs.Near, 680, 20, 200, 180);
        Put(Convs.Party, 680, 300, 200, 180);
        Ok(
            "docking: popped out ones are gone from it",
            !Rail().Contains(Convs.Company) && !Rail().Contains(Convs.Near) && Rail().Contains(Convs.Tell(Hale, here)),
            string.Join(",", Rail())
        );
        config.KeepPopped = true;
        Ok("docking: unless they should stay", Rail().Contains(Convs.Company));
        config.KeepPopped = false;
        Ok("docking: they start apart", config.Docks.Count == 3, Look());
        Shot("a0-apart");

        Drag(new(700, 33), new(560, 120), "a1-over-middle");
        Ok("docking: dropping on the middle makes tabs", config.Docks.Count == 2 && Look().StartsWith("fc=fc+[near]"), Look());
        Shot("a2-tabs");
        Ok("docking: the one behind doesn't count as seen", !plugin.Panels.All[Convs.Company].Showing);
        Say(XivChatType.FreeCompany, Juno, "still nobody?");
        Say(XivChatType.FreeCompany, Juno, "hello?");
        Frames(4);
        Shot("a3-unread");
        Ok(
            "docking: the one behind counts what's new",
            plugin.Panels.All[Convs.Near].Showing
                && !plugin.IsPopped(Convs.Tell("x", "y"))
                && (plugin.Store.Unread(Convs.Company) == 2 || w.View == Convs.Home),
            plugin.Store.Unread(Convs.Company)
        );
        w.Open(Convs.Alerts);
        Thread.Sleep(520);
        Frames(2);
        Say(XivChatType.FreeCompany, Juno, "anyone?");
        Frames(4);
        Shot("a3-unread");
        Ok("docking: with the main window elsewhere", plugin.Store.Unread(Convs.Company) == 1, plugin.Store.Unread(Convs.Company));
        ClickOn(480, 33);
        Frames(3);
        Ok(
            "docking: clicking a tab shows it",
            Of(Convs.Company).Root.Open == Convs.Company && plugin.Store.Unread(Convs.Company) == 0,
            Look()
        );
        w.Open(Convs.Near);
        Frames(3);
        Ok(
            "docking: opening it anywhere brings it up here",
            Of(Convs.Near).Root.Open == Convs.Near && w.View == Convs.Alerts,
            Look() + w.View
        );
        w.Open(Convs.Home);

        Drag(new(480, 33), new(640, 34));
        Ok("docking: tabs can be put in another order", Look().StartsWith("fc=near+"), Look());
        var was = ImGuiP.FindWindowByName(Name(Convs.Company)).Size;
        Drag(new(700, 313), new(560, 190), "a4-over-below");
        var win = ImGuiP.FindWindowByName(Name(Convs.Company));
        Ok(
            "docking: dropping on an edge puts it next to it",
            config.Docks.Count == 1 && Tree(config.Docks[0].Root).EndsWith("/party)"),
            Look()
        );
        Ok(
            "docking: the window grows for it",
            Math.Abs(win.Size.Y - (was.Y + 180 + Murmur.UI.Panels.Gap)) < 2
                && Math.Abs(win.Size.X - 200) < 2
                && Math.Abs(win.Pos.Y - 20) < 2,
            $"{win.Pos} {win.Size}"
        );
        Shot("a5-below");
        var share = config.Docks[0].Root.Share;
        Drag(new(560, 202), new(560, 160));
        Ok("docking: the line between them moves", config.Docks[0].Root.Share < share - 0.05f, config.Docks[0].Root.Share);
        Drag(new(560, 160), new(560, 202));

        var party = plugin.Panels.All[Convs.Party];
        ClickOn(520, 368);
        Type("coming");
        Frames(2);
        Shot("a6-typing");
        Ok(
            "docking: each part has its own box",
            party.Input.Active && party.Input.Text == "coming" && plugin.Panels.All[Convs.Near].Input.Text == "",
            party.Input.Text
        );
        party.Input.SetText("", 0);
        Frames(2);
        var tree = Tree(config.Docks[0].Root);
        var whole = ImGuiP.FindWindowByName(Name(Convs.Company)).Size;
        config.PinnedTools = ["find", "hide", "fold"];
        Frames(2);
        ClickOn(579, 33);
        Frames(5);
        config.PinnedTools = null;
        Shot("a6-split-folded");
        var row = ImGuiP.FindWindowByName(Name(Convs.Company)).Size;
        Ok("folding: a split window folds into one row", row.Y is > 20 and < 34 && Tree(config.Docks[0].Root) == tree, row);
        plugin.SyncPopouts();
        Frames(3);
        ClickOn(625, 33);
        Frames(5);
        row = ImGuiP.FindWindowByName(Name(Convs.Company)).Size;
        Ok("folding: and back into its parts", Vector2.Distance(row, whole) < 2 && Tree(config.Docks[0].Root) == tree, $"{row} {whole}");
        Drag(new(480, 218), new(760, 420), "a7-taking-out");
        Ok("docking: dragging a part by its name takes it out", config.Docks.Count == 2 && Of(Convs.Party).Tabs().Count() == 1, Look());
        win = ImGuiP.FindWindowByName(Name(Convs.Company));
        Ok(
            "docking: the rest is as big as before",
            Math.Abs(win.Size.Y - 180) < 3 && Math.Abs(win.Pos.Y - 20) < 2,
            $"{win.Pos} {win.Size}"
        );
        win = ImGuiP.FindWindowByName(Name(Of(Convs.Party).Id));
        Ok(
            "docking: it lands under the mouse",
            win.Pos.X < 760 && win.Pos.X + win.Size.X > 760 && win.Pos.Y < 420 && win.Pos.Y > 390,
            $"{win.Pos} {win.Size}"
        );
        Drag(new(480, 33), new(560, 420), "a8-tab-out");
        Ok("docking: so does dragging a tab away", config.Docks.Count == 3, Look());

        Put(Of(Convs.Company).Id, 460, 20, 200, 180);
        Put(Of(Convs.Near).Id, 460, 300, 200, 180);
        Put(Of(Convs.Party).Id, 680, 300, 200, 180);
        io.AddKeyEvent(ImGuiKey.ModShift, true);
        io.AddKeyEvent(ImGuiKey.LeftShift, true);
        Drag(new(700, 313), new(560, 120));
        io.AddKeyEvent(ImGuiKey.ModShift, false);
        io.AddKeyEvent(ImGuiKey.LeftShift, false);
        Frames(2);
        Ok("docking: Shift leaves it apart", config.Docks.Count == 3, Look());
        Put(Of(Convs.Party).Id, 680, 300, 200, 180);
        Vector2 At(string conv) => ImGuiP.FindWindowByName(Name(Of(conv).Id)).Pos;
        Of(Convs.Party).Locked = true;
        Frames(2);
        Drag(new(700, 313), new(560, 120));
        Ok(
            "docking: a locked one stays put",
            config.Docks.Count == 3 && At(Convs.Party) == new Vector2(680, 300),
            $"{At(Convs.Party)} {Look()}"
        );
        Drag(new(480, 313), new(780, 400));
        Ok("docking: others still move, but not into it", config.Docks.Count == 3 && At(Convs.Near) != new Vector2(460, 300), Look());
        Put(Of(Convs.Near).Id, 460, 300, 200, 180);
        Of(Convs.Party).Locked = false;
        config.Locked = true;
        Frames(2);
        Drag(new(700, 313), new(740, 353));
        Ok("docking: the main window's lock leaves popouts alone", At(Convs.Party) != new Vector2(680, 300), At(Convs.Party));
        Put(Of(Convs.Party).Id, 680, 300, 200, 180);

        config.SplitLock();
        Ok("docking: once told apart, a lock stays with its window", config.Docks.TrueForAll(d => !d.Locked));
        config.LocksApart = false;
        config.SplitLock();
        Ok("docking: the old lock for all is kept", config.Locked && config.Docks.TrueForAll(d => d.Locked));
        config.LockAll(false);
        Ok("docking: settings unlock them all", !config.Locked && !config.Docks.Exists(d => d.Locked));
        Frames(2);

        var other = false;
        alsoDraw = () =>
        {
            ImGui.SetNextWindowPos(new Vector2(460, 20), ImGuiCond.Appearing);
            ImGui.SetNextWindowSize(new Vector2(200, 180), ImGuiCond.Appearing);
            if (ImGui.Begin("Some other plugin"))
            {
                ImGui.TextUnformatted("Not Murmur");
            }
            other = ImGui.IsWindowDocked();
            ImGui.End();
        };
        Put(Of(Convs.Company).Id, 20, 10, 200, 180);
        Frames(3);
        Drag(new(720, 308), new(560, 110), "a9-other-plugin");
        Shot("b0-with-other");
        win = ImGuiP.FindWindowByName(Name(Of(Convs.Party).Id));
        Ok(
            "docking: other plugins' windows are joined the ImGui way",
            other && win.DockIsActive && config.Docks.Count == 3,
            $"{other} {win.DockIsActive} {Look()}"
        );
        Ok(
            "docking: with its name on the tab",
            System
                .Text.Encoding.UTF8.GetString(
                    System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(win.Handle->Name)
                )
                .StartsWith("Party###")
        );
        Drag(new(500, 308), new(120, 100));
        win = ImGuiP.FindWindowByName(Name(Of(Convs.Company).Id));
        Ok("docking: and panels each other in ours", !win.DockIsActive && Of(Convs.Company) == Of(Convs.Near), Look());
        alsoDraw = null;
        config.Popouts.Clear();
        plugin.SyncPopouts();
        Frames(4);
        Ok("docking: closing all of them leaves nothing", config.Docks.Count == 0 && Rail().Contains(Convs.Company), Look());

        TestTabDragging();
        TestSides();
        TestHalves();
        TestTabOrder();
        TestQuiet();

        foreach (var c in new[] { Convs.Company, Convs.Near })
            w.TogglePop(c);
        Frames(5);
        var node = ImGuiP.DockBuilderAddNode();
        ImGuiP.DockBuilderSetNodePos(node, new Vector2(480, 40));
        ImGuiP.DockBuilderSetNodeSize(node, new Vector2(300, 200));
        foreach (var c in new[] { Convs.Company, Convs.Near })
            ImGuiP.DockBuilderDockWindow(Name(c), node);
        ImGuiP.DockBuilderFinish(node);
        Frames(8);
        Ok(
            "docking: old ImGui docks between panels come apart",
            !ImGuiP.FindWindowByName(Name(Convs.Company)).DockIsActive || !ImGuiP.FindWindowByName(Name(Convs.Near)).DockIsActive
        );
        Shot("b1-old-dock");

        config.Docks =
        [
            new Dock
            {
                Id = "fc",
                Root = new DockPart
                {
                    A = new DockPart { Tabs = [Convs.Company, "gone"], Open = "gone" },
                    B = new DockPart { Tabs = [Convs.Near], Open = Convs.Near },
                    Share = 0.4f,
                },
            },
        ];
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(config.Docks);
        config.Docks = Newtonsoft.Json.JsonConvert.DeserializeObject<List<Dock>>(json)!;
        config.Popouts.Clear();
        plugin.SyncPopouts();
        config.Docks = Newtonsoft.Json.JsonConvert.DeserializeObject<List<Dock>>(json)!;
        config.Popouts = [Convs.Company, Convs.Near];
        plugin.SyncPopouts();
        Frames(5);
        Ok("docking: it is kept over a restart", Look() == "fc=(fc|near)" && !json.Contains("\"At\""), Look() + json);
        Put("fc", 460, 20, 420, 200);
        Shot("b2-side-by-side");

        w.Open(Convs.Party);
        for (var i = 0; i < 300; i++)
            Say(XivChatType.Party, i % 2 == 0 ? Sela : Miri, "line number " + i);
        Thread.Sleep(520);
        Frames(40);
        ScrollCheck("main", w.At.X + w.Width - 8, w.At.Y + 35, w.At.Y + 235);
        w.TogglePop(Convs.Party);
        w.Open(Convs.Alerts);
        Frames(6);
        Put(Of(Convs.Party).Id, 460, 240, 300, 220);
        Frames(4);
        ScrollCheck("panel", 752, 272, 410);
        w.Open(Convs.Home);
        void ScrollCheck(string what, float x, float top, float end)
        {
            // Their text would count as being in the list.
            plugin.Config.Previews = false;
            plugin.Previews.Seen(Convs.Party);
            Shot("c0-scroll-" + what);
            Ok($"scroll bar, {what}: starts at the end", Paint.Letters().Contains("number299"));
            var id = config.Docks.Select(d => d.Root.Size).ToList();
            var wide = w.Width;
            io.AddMousePosEvent(x, end - 10);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 10; i++)
            {
                io.AddMousePosEvent(x, end - 10 + ((top - 40 - end) * i / 10));
                Frames(1);
            }
            Frames(3);
            Shot("c1-scrolled-" + what);
            Ok($"scroll bar, {what}: dragging goes all the way up", Paint.Letters().Contains("number0"), Paint.Letters().Length);
            Ok($"scroll bar, {what}: and resizes nothing", w.Width == wide && id.SequenceEqual(config.Docks.Select(d => d.Root.Size)));
            Say(XivChatType.Party, Sela, "one more");
            Frames(4);
            Ok($"scroll bar, {what}: something new doesn't pull it away", !Paint.Letters().Contains("onemore"));
            io.AddMousePosEvent(x, end + 40);
            Frames(3);
            io.AddMouseButtonEvent(0, false);
            Frames(4);
            Ok($"scroll bar, {what}: and all the way down", Paint.Letters().Contains("onemore"));
            ClickOn(x, (top + end) / 2);
            Ok(
                $"scroll bar, {what}: a click beside the grip goes there",
                !Paint.Letters().Contains("onemore") && !Paint.Letters().Contains("number0")
            );
            io.AddMouseWheelEvent(0, -9);
            Frames(3);
            io.AddMouseWheelEvent(0, -90);
            Frames(4);
            Say(XivChatType.Party, Sela, "last of all");
            Frames(30);
            Ok($"scroll bar, {what}: at the end it follows again", Paint.Letters().Contains("lastofall"));
            plugin.Store.Clear();
            for (var i = 0; i < 300; i++)
                Say(XivChatType.Party, i % 2 == 0 ? Sela : Miri, "line number " + i);
            Frames(30);
            plugin.Config.Previews = true;
        }

        void TestQuiet()
        {
            ImGuiWindowPtr Win(string conv) => ImGuiP.FindWindowByName(Name(Of(conv).Id));
            PanelWindow Pane(string conv) => windows.Windows.OfType<PanelWindow>().Single(p => p.Dock == Of(conv));
            void Rest(float x = 700, float y = 30)
            {
                io.AddMousePosEvent(x, y);
                Frames(3);
            }
            void Wait()
            {
                Thread.Sleep(1050);
                Frames(60);
            }
            float Side() => plugin.Side.Drawn.At.X - (w.At.X + w.Width);
            w.Open(Convs.Alerts);
            var docked = Convs.Tell(Juno, here);
            Say(XivChatType.TellIncoming, Juno, "hi");
            config.Popouts.Add(docked);
            plugin.SyncPopouts();
            Frames(4);
            Put(Of(docked).Id, 640, 20, 240, 190);
            Drag(new(660, 33), new(w.At.X + w.Width - 20, w.At.Y + 150));
            Rest();
            Say(XivChatType.TellIncoming, Juno, "are you there?");
            Frames(4);
            Bright();
            Shot("h0-tell-beside");
            Ok(
                "docked tell: flashes while it's open",
                Of(docked).Beside == DockSide.Right && plugin.Store.Unread(docked) == 0 && plugin.Flashes(docked) && !plugin.Flashes(w.View)
            );
            Pane(docked).Minimise();
            Frames(4);
            plugin.Unnoticed.Opened(docked);
            Thread.Sleep(520);
            Say(XivChatType.TellIncoming, Juno, "hello?");
            Frames(4);
            Bright();
            Shot("h0-tell-slim");
            Ok("docked tell: and minimised", Of(docked).Folded && plugin.Flashes(docked));
            w.ClosePop(docked);
            Frames(4);

            config.Popouts.Add(Convs.Company);
            plugin.SyncPopouts();
            Frames(4);
            Put(Of(Convs.Company).Id, 640, 20, 240, 190);
            Drag(new(660, 33), new(w.At.X + w.Width - 20, w.At.Y + 150));
            Rest();
            var pane = Pane(Convs.Company);
            ClickOn(Win(Convs.Company).Pos.X + 240 - 59, w.At.Y + 13);
            Frames(5);
            Rest();
            Shot("h0-column");
            Ok(
                "docked minimise: a slim column beside the chat",
                Of(Convs.Company).Folded && Win(Convs.Company).Size == new Vector2(36, w.Height),
                Win(Convs.Company).Size
            );
            Ok("docked minimise: the side tabs come along", Math.Abs(Side() - 36) < 1, Side());
            Thread.Sleep(520);
            Say(XivChatType.FreeCompany, Juno, "anyone for maps?");
            Frames(4);
            Shot("h1-column-unread");
            Ok(
                "docked minimise: counts what's new",
                plugin.Store.Unread(Convs.Company) == 1 && Of(Convs.Company).Folded,
                plugin.Store.Unread(Convs.Company)
            );
            ClickOn(w.At.X + w.Width + 18, w.At.Y + 46);
            Frames(5);
            Ok(
                "docked minimise: a click on its icon opens it again",
                !Of(Convs.Company).Folded && Math.Abs(Win(Convs.Company).Size.X - 240) < 1 && plugin.Store.Unread(Convs.Company) == 0,
                Win(Convs.Company).Size
            );
            pane.Minimise();
            Frames(3);
            Drag(new(w.At.X + w.Width + 18, w.At.Y + 46), new(680, 60));
            Ok(
                "docked minimise: its icon can be dragged off",
                Of(Convs.Company).Beside == DockSide.Middle && !Of(Convs.Company).Folded && Math.Abs(Win(Convs.Company).Size.X - 235) < 8,
                Win(Convs.Company).Size
            );
            Put(Of(Convs.Company).Id, 640, 20, 240, 190);
            Drag(new(660, 33), new(w.At.X + 230, w.At.Y + w.Height - 15));
            pane = Pane(Convs.Company);
            pane.Minimise();
            Rest();
            Frames(3);
            Shot("h2-row");
            Ok(
                "docked minimise: below the chat it is one row",
                Win(Convs.Company).Size.X == w.Width && Win(Convs.Company).Size.Y is > 20 and < 34,
                Win(Convs.Company).Size
            );
            ClickOn(w.At.X + 40, w.At.Y + w.Height + 13);
            Frames(5);
            Ok(
                "docked minimise: and opens the same way",
                !Of(Convs.Company).Folded && Math.Abs(Win(Convs.Company).Size.Y - 190) < 1,
                Win(Convs.Company).Size
            );
            plugin.Panels.Separate(Convs.Company);
            Frames(3);
            Put(Of(Convs.Company).Id, 640, 20, 240, 190);
            Drag(new(660, 33), new(w.At.X + w.Width - 20, w.At.Y + 150));
            pane = Pane(Convs.Company);

            config.PopoutFade = 1;
            Rest();
            Wait();
            Ok("fading: not unless it was asked for", pane.Shown == 1 && !pane.Gone);
            Of(Convs.Company).Fades = true;
            pane.Stir();
            Frames(2);
            Ok("fading: not right away", pane.Shown == 1, pane.Shown);
            Thread.Sleep(1050);
            Frames(18);
            Shot("h3-fading");
            Ok("fading: bit by bit", pane.Shown is > 0 and < 1, pane.Shown);
            Frames(40);
            Shot("h4-gone");
            Ok("fading: then it is out of sight", pane.Gone && Math.Abs(Side()) < 1, $"{pane.Shown} {Side()}");
            Ok("fading: and no window is left there", !Win(Convs.Company).Active && !pane.DrawConditions());
            ClickOn(w.At.X + w.Width + 120, w.At.Y + 250);
            Rest();
            Wait();
            Ok("fading: nothing holds on to the mouse", pane.Gone && !io.WantCaptureMouse && !io.WantCaptureKeyboard);
            Say(XivChatType.Party, Sela, "pulling");
            Frames(20);
            Ok("fading: other chats don't bring it back", pane.Gone);
            Thread.Sleep(520);
            Say(XivChatType.FreeCompany, Juno, "last call!");
            Ok(
                "fading: something new there doesn't count as unread",
                plugin.Store.Unread(Convs.Company) == 0,
                plugin.Store.Unread(Convs.Company)
            );
            Frames(20);
            Shot("h5-back");
            Ok("fading: and brings it back", pane.Shown == 1 && Math.Abs(Side() - 240) < 1, $"{pane.Shown} {Side()}");
            Wait();
            Ok("fading: until it is quiet again", pane.Gone);
            var middle = new Vector2(w.At.X + w.Width + 120, w.At.Y + 200);
            io.AddMouseButtonEvent(1, true);
            Rest(middle.X, middle.Y);
            Frames(15);
            Ok("fading: not from turning the camera", pane.Gone);
            io.AddMouseButtonEvent(1, false);
            Frames(15);
            Ok("fading: hovering over its place shows it", pane.Shown == 1, pane.Shown);
            Wait();
            Ok("fading: for as long as the mouse is there", pane.Shown == 1, pane.Shown);
            var panel = plugin.Panels.All[Convs.Company];
            panel.Input.SetText("wait for", 8);
            Rest();
            Wait();
            Ok("fading: not with something unsent in it", pane.Shown == 1, pane.Shown);
            panel.Input.SetText("", 0);
            Wait();
            Ok("fading: and after that it goes", pane.Gone);
            panel.Input.Focus();
            Frames(15);
            Ok("fading: comes back to be typed in", pane.Shown == 1 && panel.Input.Active, pane.Shown);
            ClickOn(700, 30);
            Rest();
            Wait();
            Ok("fading: and goes once that is done", pane.Gone && !io.WantCaptureKeyboard);
            w.Open(Convs.Company);
            Frames(15);
            Ok("fading: opening the chat shows it", pane.Shown == 1 && w.View == Convs.Alerts, pane.Shown);
            pane.Minimise();
            Frames(2);
            Wait();
            Ok("fading: a minimised one stays", !pane.Gone);
            config.PopoutFade = 10;
            config.Popouts.Clear();
            plugin.SyncPopouts();
            w.Open(Convs.Home);
            Frames(5);
        }

        void TestTabOrder()
        {
            string All() => string.Join(" ", Rail().Select(c => Convs.IsTell(c) ? "tell" : c));
            Vector2 Icon(int n) => w.At + new Vector2(18, 18 + (n * 28));
            Ok("tab order: dragging tabs out never changed it", config.TabOrder.Count == 0, string.Join(" ", config.TabOrder));
            var usual = Rail();
            w.Open(Convs.Home);
            Say(XivChatType.TellIncoming, Juno, "you there?");
            Frames(3);
            Ok("tab order: two tells to start with", Rail().Count(Convs.IsTell) == 2, All());
            var (company, party) = (Rail().IndexOf(Convs.Company), Rail().IndexOf(Convs.Party));
            Drag(Icon(party), Icon(company) - new Vector2(0, 6), "g0-reorder");
            Ok(
                "tab order: dragged above another",
                Rail().IndexOf(Convs.Party) == company && Rail().IndexOf(Convs.Company) == company + 1,
                All()
            );
            Ok("tab order: letting go opens nothing", w.View == Convs.Home && config.Popouts.Count == 0, w.View);
            Drag(Icon(0), Icon(2) + new Vector2(0, 6));
            Ok("tab order: Home moves too", Rail().IndexOf(Convs.Home) == 2, All());
            Drag(Icon(Rail().FindIndex(Convs.IsTell)), Icon(0) - new Vector2(0, 6));
            Ok("tab order: tells move together", Convs.IsTell(Rail()[0]) && Convs.IsTell(Rail()[1]) && !Convs.IsTell(Rail()[2]), All());
            Shot("g1-reordered");
            var order = All();
            var from = Icon(Rail().IndexOf(Convs.Party));
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            foreach (var to in new[] { from + new Vector2(5, 40), from + new Vector2(8, 70), new Vector2(560, 120) })
            {
                io.AddMousePosEvent(to.X, to.Y);
                Frames(3);
            }
            io.AddMouseButtonEvent(0, false);
            Frames(5);
            Ok("tab order: out at an angle pops it out", config.Popouts.Contains(Convs.Party), Look());
            config.Popouts.Clear();
            plugin.SyncPopouts();
            Frames(4);
            Ok("tab order: and leaves the order alone", All() == order, All() + " was " + order);
            var at = Icon(Rail().IndexOf(Convs.Company));
            Drag(at, at + new Vector2(3, 8));
            Ok("tab order: a slip while clicking still opens it", w.View == Convs.Company && All() == order, w.View);
            w.TogglePop(Convs.Company);
            Frames(5);
            w.TogglePop(Convs.Company);
            Frames(5);
            Ok("tab order: a popout comes back to its place", All() == order, All());
            var json = Newtonsoft.Json.JsonConvert.SerializeObject(config.TabOrder);
            Ok("tab order: names nobody", !json.Contains("Juno") && !json.Contains("Hale"), json);
            config.TabOrder.Clear();
            Ok("tab order: and reset", Rail().Where(c => !Convs.IsTell(c)).SequenceEqual(usual.Where(c => !Convs.IsTell(c))), All());
            w.Open(Convs.Home);
            Frames(3);
        }

        // Every side of the chat, and every spot on what is docked there.
        void TestHalves()
        {
            var (start, wide, tall) = (w.At, w.Width, w.Height);
            ImGuiWindowPtr Pop(string conv) => ImGuiP.FindWindowByName(Name(Of(conv).Id));
            DockPart Leaf(string conv) => Of(conv).Find(conv)!;
            void Float(string conv, Vector2 at, Vector2 size)
            {
                config.Popouts.Add(conv);
                plugin.SyncPopouts();
                Frames(4);
                Put(Of(conv).Id, at.X, at.Y, size.X, size.Y);
            }
            void Clear()
            {
                config.Popouts.Clear();
                plugin.SyncPopouts();
                Frames(3);
                ImGui.SetWindowPos("x###MurmurMain", new Vector2(250, 180));
                ImGui.SetWindowSize("x###MurmurMain", new Vector2(360, 220));
                Frames(2);
            }
            void Beside(DockSide side, float thick = 150)
            {
                Clear();
                Float(Convs.Company, new(20, 20), new(200, 140));
                (Of(Convs.Company).Beside, Of(Convs.Company).Thick) = (side, thick);
                Frames(3);
                Float(Convs.Near, new(690, 10), new(190, 120));
            }
            Vector2 In(DockPart p, float x, float y) => p.At + new Vector2(p.Size.X * x, 26 + ((p.Size.Y - 26) * y));
            Vector2 Held(string conv) => Leaf(conv).At + new Vector2(20, 13);

            foreach (var side in new[] { DockSide.Above, DockSide.Below, DockSide.Left, DockSide.Right })
            foreach (var drop in new[] { DockSide.Left, DockSide.Right, DockSide.Above, DockSide.Below, DockSide.Middle })
            {
                Beside(side);
                var (was, at) = (Leaf(Convs.Company).Size, Leaf(Convs.Company).At);
                var to = drop switch
                {
                    DockSide.Left => In(Leaf(Convs.Company), 0.05f, 0.5f),
                    DockSide.Right => In(Leaf(Convs.Company), 0.95f, 0.5f),
                    DockSide.Above => In(Leaf(Convs.Company), 0.5f, 0.05f),
                    DockSide.Below => In(Leaf(Convs.Company), 0.5f, 0.95f),
                    _ => Leaf(Convs.Company).At + new Vector2(50, 12),
                };
                Drag(Held(Convs.Near), to, side == DockSide.Above && drop == DockSide.Right ? "e9-half" : null);
                var shape = drop switch
                {
                    DockSide.Left => "(near|fc)",
                    DockSide.Right => "(fc|near)",
                    DockSide.Above => "(near/fc)",
                    DockSide.Below => "(fc/near)",
                    _ => "fc+[near]",
                };
                var what = $"halves: dropped {drop} on one {side}";
                Ok(what, Of(Convs.Near) == Of(Convs.Company) && Tree(Of(Convs.Near).Root) == shape, Look());
                if (drop == DockSide.Middle || Of(Convs.Near) != Of(Convs.Company))
                    continue;
                var (a, b, all) = (Leaf(Convs.Company).Size, Leaf(Convs.Near).Size, Pop(Convs.Near).Size);
                var flat = side is DockSide.Above or DockSide.Below;
                var along = flat == drop is DockSide.Left or DockSide.Right;
                // Along the chat they share its length. The other way it grows, and both keep their size.
                Ok(
                    what + ", and both fit",
                    along
                        ? Math.Abs(flat ? a.X - b.X : a.Y - b.Y) < 3
                            && Vector2.Distance(all, Pop(Convs.Company).Size) < 1
                            && Math.Abs(flat ? a.Y - was.Y : a.X - was.X) < 3
                        : Math.Abs(flat ? a.Y - was.Y : a.X - was.X) < 4
                            && Math.Abs(flat ? b.Y - 120 : b.X - 190) < 8
                            && Math.Abs(flat ? a.X - was.X : a.Y - was.Y) < 3,
                    $"{was} {at} -> {a} {b} {all}"
                );
                if (side == DockSide.Above && drop == DockSide.Right)
                    Shot("e9-half-done");
            }

            // Held by its name, with most of it over the right half, as people do.
            Beside(DockSide.Above);
            Drag(Held(Convs.Near), In(Leaf(Convs.Company), 0.55f, 0.3f));
            Ok("halves: where most of it is counts too", Tree(Of(Convs.Near).Root) == "(fc|near)", Look());
            Float(Convs.Party, new(690, 10), new(190, 120));
            Drag(Held(Convs.Party), In(Leaf(Convs.Near), 0.95f, 0.5f));
            Ok(
                "halves: a half can be halved, and the other stays",
                Tree(Of(Convs.Party).Root) == "(fc|(near|party))"
                    && Math.Abs(Leaf(Convs.Company).Size.X - 178) < 4
                    && Math.Abs(Leaf(Convs.Near).Size.X - Leaf(Convs.Party).Size.X) < 3,
                $"{Look()} {Leaf(Convs.Company).Size} {Leaf(Convs.Near).Size} {Leaf(Convs.Party).Size}"
            );
            Shot("e9-three");

            // Locked ones, with and without Ctrl.
            void Ctrl(bool down)
            {
                io.AddKeyEvent(ImGuiKey.ModCtrl, down);
                io.AddKeyEvent(ImGuiKey.LeftCtrl, down);
                Frames(2);
            }
            Beside(DockSide.Above);
            Of(Convs.Company).Locked = true;
            Drag(Held(Convs.Near), In(Leaf(Convs.Company), 0.9f, 0.5f), "e9-locked", false);
            Ok(
                "locked: says so",
                plugin.Panels.Barred == Of(Convs.Company).Id && Paint.Letters().Contains("HoldCtrltodock"),
                Paint.Letters()
            );
            config.CtrlUnlocks = false;
            Ctrl(true);
            Ok("locked: Ctrl does nothing when that is off", plugin.Panels.Barred.Length > 0 && plugin.Panels.Over is null);
            config.CtrlUnlocks = true;
            Frames(2);
            Ok("locked: with Ctrl it takes things", plugin.Panels.Barred == "" && plugin.Panels.Over is { Side: DockSide.Right });
            io.AddMouseButtonEvent(0, false);
            Frames(5);
            Ctrl(false);
            Ok("locked: and stays locked", Tree(Of(Convs.Near).Root) == "(fc|near)" && Of(Convs.Near).Locked, Look());
            Drag(Held(Convs.Near), new(700, 60));
            Ok("locked: nothing comes out of it", Of(Convs.Near) == Of(Convs.Company), Look());
            Ctrl(true);
            Drag(Held(Convs.Near), new(700, 60));
            Ctrl(false);
            Ok(
                "locked: with Ctrl it does, and the rest stays locked",
                Of(Convs.Near) != Of(Convs.Company)
                    && Of(Convs.Company) is { Locked: true, Beside: DockSide.Above }
                    && !Of(Convs.Near).Locked,
                Look()
            );
            Put(Of(Convs.Near).Id, 690, 10, 190, 120);
            Of(Convs.Near).Locked = true;
            Frames(2);
            Ctrl(true);
            Drag(Held(Convs.Near), Held(Convs.Near) + new Vector2(0, 250));
            Ok("locked: with Ctrl one moves", Of(Convs.Near).Locked && Pop(Convs.Near).Pos.Y > 200, Pop(Convs.Near).Pos);
            Drag(
                Pop(Convs.Near).Pos + Pop(Convs.Near).Size - new Vector2(3),
                Pop(Convs.Near).Pos + Pop(Convs.Near).Size + new Vector2(10, 30)
            );
            Ok("locked: and changes size", Pop(Convs.Near).Size.Y > 140, Pop(Convs.Near).Size);
            Ctrl(false);

            // On their own, wide and tall ones.
            foreach (
                var (size, x, y, shape) in new[]
                {
                    (new Vector2(460, 150), 0.8f, 0.5f, "(fc|near)"),
                    (new Vector2(460, 150), 0.1f, 0.5f, "(near|fc)"),
                    (new Vector2(460, 150), 0.42f, 0.95f, "(fc/near)"),
                    (new Vector2(180, 400), 0.5f, 0.8f, "(fc/near)"),
                    (new Vector2(180, 400), 0.5f, 0.1f, "(near/fc)"),
                    (new Vector2(180, 400), 0.95f, 0.45f, "(fc|near)"),
                }
            )
            {
                Clear();
                Float(Convs.Company, new(20, 20), size);
                Float(Convs.Near, new(690, 10), new(190, 120));
                Drag(Held(Convs.Near), In(Leaf(Convs.Company), x, y));
                var (a, b) = (Leaf(Convs.Company).Size, Leaf(Convs.Near).Size);
                Ok(
                    $"halves: apart, {size.X}x{size.Y} at {x:0.00} {y:0.00}",
                    Tree(Of(Convs.Near).Root) == shape && a.X > 100 && b.X > 100 && a.Y > 80 && b.Y > 80,
                    $"{Look()} {a} {b}"
                );
            }

            Clear();
            ImGui.SetWindowPos("x###MurmurMain", start);
            ImGui.SetWindowSize("x###MurmurMain", new Vector2(wide, tall));
            Frames(3);
        }

        void TestSides()
        {
            ImGuiWindowPtr Pop(string conv) => ImGuiP.FindWindowByName(Name(Of(conv).Id));
            Vector2 End() => w.At + new Vector2(w.Width, w.Height);
            string Where(string conv) => $"{Pop(conv).Pos} {Pop(conv).Size} beside {w.At} {w.Width}x{w.Height}";
            void PopOut(string conv, float x = 760, float y = 20)
            {
                config.Popouts.Add(conv);
                plugin.SyncPopouts();
                Frames(4);
                Put(Of(conv).Id, x, y, 260, 190);
            }
            Vector2 Head(string conv) => Of(conv).Find(conv)!.At + new Vector2(20, 13);
            var (start, wide, tall) = (w.At, w.Width, w.Height);
            Say(XivChatType.FreeCompany, Juno, "maps at nine, bring food");
            Say(XivChatType.Say, Miri, "evening all");
            PopOut(Convs.Company);
            Drag(Head(Convs.Company), new(End().X - 25, w.At.Y + 150), "e0-over-right", false);
            Ok("sides: the right edge of the chat takes it", plugin.Panels.OverMain == DockSide.Right, plugin.Panels.OverMain);
            io.AddMouseButtonEvent(0, false);
            Frames(5);
            Shot("e1-right");
            Ok(
                "sides: it sits against it, just as tall",
                Pop(Convs.Company).Pos == new Vector2(End().X, w.At.Y) && Vector2.Distance(Pop(Convs.Company).Size, new(260, w.Height)) < 2,
                Where(Convs.Company)
            );
            Ok("sides: the chat keeps its size", w.At == start && w.Width == wide && w.Height == tall, Where(Convs.Company));
            Ok("sides: ImGui docks nothing", !ImGuiP.FindWindowByName("x###MurmurMain").DockIsActive && !Pop(Convs.Company).DockIsActive);
            Ok("sides: the side tabs come after it", Math.Abs(plugin.Side.Drawn.At.X - End().X - 260) < 2, plugin.Side.Drawn);
            plugin.Side.Show(SidePanel.Zone);
            Frames(4);
            Shot("e2-right-list");
            plugin.Side.Show("");
            Frames(3);

            ImGui.SetWindowPos("x###MurmurMain", start + new Vector2(30, 24));
            ImGui.SetWindowSize("x###MurmurMain", new Vector2(wide - 40, tall + 30));
            Frames(3);
            Ok(
                "sides: it goes along when the chat moves or grows",
                w.At == start + new Vector2(30, 24)
                    && Pop(Convs.Company).Pos == new Vector2(End().X, w.At.Y)
                    && Pop(Convs.Company).Size.Y == w.Height,
                Where(Convs.Company)
            );
            ImGui.SetWindowPos("x###MurmurMain", start);
            ImGui.SetWindowSize("x###MurmurMain", new Vector2(wide, tall));
            Frames(3);
            var edge = new Vector2(End().X + 258, w.At.Y + 150);
            Drag(edge, edge - new Vector2(60, 0));
            Ok("sides: its far edge makes it narrower", Math.Abs(Pop(Convs.Company).Size.X - 200) < 4, Where(Convs.Company));
            Drag(Pop(Convs.Company).Pos + new Vector2(110, 13), Pop(Convs.Company).Pos + new Vector2(160, 60));
            Ok("sides: only its name pulls it off", Of(Convs.Company).Beside == DockSide.Right, Where(Convs.Company));

            PopOut(Convs.Near);
            Drag(Head(Convs.Near), new(w.At.X + 230, End().Y - 20), "e3-over-below", false);
            io.AddMouseButtonEvent(0, false);
            Frames(5);
            Shot("e4-right-below");
            Ok(
                "sides: another one below",
                Of(Convs.Near).Beside == DockSide.Below
                    && Math.Abs(Pop(Convs.Near).Pos.Y - End().Y) < 1
                    && Math.Abs(Pop(Convs.Near).Size.X - w.Width) < 1,
                Where(Convs.Near)
            );
            Ok("sides: moved up to stay on the screen", End().Y + Pop(Convs.Near).Size.Y <= io.DisplaySize.Y + 1, Where(Convs.Near));

            PopOut(Convs.Party);
            Drag(Head(Convs.Party), new(End().X - 25, w.At.Y + 150));
            Shot("e5-two-right");
            Ok(
                "sides: a second one on the same side goes in between",
                Of(Convs.Party) == Of(Convs.Company)
                    && Tree(Of(Convs.Party).Root) == "(party|fc)"
                    && Of(Convs.Party).Beside == DockSide.Right,
                Look()
            );
            Ok("sides: with room for both", Math.Abs(Pop(Convs.Party).Size.X - 465) < 6, Where(Convs.Party));
            Drag(Head(Convs.Party), new(760, 450));
            Ok(
                "sides: pulling one out leaves the other",
                Of(Convs.Party).Beside == DockSide.Middle && Of(Convs.Company).Beside == DockSide.Right,
                Look()
            );
            Ok("sides: as wide as before", Math.Abs(Pop(Convs.Company).Size.X - 200) < 8, Where(Convs.Company));
            Put(Of(Convs.Party).Id, 760, 20, 260, 190);
            Drag(Head(Convs.Party), Of(Convs.Company).Root.At + new Vector2(100, 120));
            Ok("sides: dropping on a docked one makes tabs there", Tree(Of(Convs.Company).Root) == "fc+[party]", Look());
            Drag(Head(Convs.Party) + new Vector2(78, 0), new(w.At.X + 18, w.At.Y + 150));
            Ok("sides: tabs go back from there", !config.Popouts.Contains(Convs.Party), Look());

            var json = Newtonsoft.Json.JsonConvert.SerializeObject(config.Docks);
            config.Docks = Newtonsoft.Json.JsonConvert.DeserializeObject<List<Dock>>(json)!;
            plugin.SyncPopouts();
            Frames(4);
            Ok("sides: kept over a restart", Of(Convs.Company).Beside == DockSide.Right && Pop(Convs.Company).Pos.X == End().X, json);

            Vector2 Low(bool right) =>
                Pop(Convs.Near).Pos + new Vector2(right ? Pop(Convs.Near).Size.X - 6 : 6, Pop(Convs.Near).Size.Y - 2);
            var deep = Pop(Convs.Near).Size.Y;
            Drag(Low(true), Low(true) - new Vector2(120, 0), "e5a-corner");
            Shot("e5b-narrower");
            Ok(
                "sides: a corner makes it narrower than the chat",
                Math.Abs(Pop(Convs.Near).Size.X - (w.Width - 120)) < 8
                    && Pop(Convs.Near).Pos.X == w.At.X
                    && Math.Abs(Pop(Convs.Near).Size.Y - deep) < 4,
                Where(Convs.Near)
            );
            var part = Pop(Convs.Near).Size.X / w.Width;
            ImGui.SetWindowSize("x###MurmurMain", new Vector2(w.Width + 60, w.Height));
            Frames(3);
            Ok("sides: and it grows along with the chat", Math.Abs((Pop(Convs.Near).Size.X / w.Width) - part) < 0.02f, Where(Convs.Near));
            ImGui.SetWindowSize("x###MurmurMain", new Vector2(w.Width - 60, w.Height));
            Frames(3);
            Drag(Low(true), new(End().X - 4, Low(true).Y));
            Ok("sides: it stays at the chat's corner", Of(Convs.Near).End == 1 && Pop(Convs.Near).Size.X == w.Width, Where(Convs.Near));
            Drag(Low(true), new(End().X + 180, Low(true).Y));
            Shot("e5c-across");
            Ok(
                "sides: or goes on below its neighbour",
                Math.Abs(Pop(Convs.Near).Size.X - w.Width - Pop(Convs.Company).Size.X) < 2,
                Where(Convs.Near)
            );
            Drag(Low(false), Low(false) + new Vector2(90, 0));
            Shot("e5d-from-the-left");
            Ok(
                "sides: the other corner too",
                Math.Abs(Pop(Convs.Near).Pos.X - w.At.X - 90) < 8
                    && Math.Abs(Pop(Convs.Near).Pos.X + Pop(Convs.Near).Size.X - End().X - Pop(Convs.Company).Size.X) < 2,
                Where(Convs.Near)
            );
            Drag(Low(true), new(w.At.X, Low(true).Y));
            Ok("sides: there is always some of it left", Pop(Convs.Near).Size.X is > 100 and < 200, Where(Convs.Near));
            (Of(Convs.Near).Start, Of(Convs.Near).End) = (0, 1);
            Frames(3);
            var side = Pop(Convs.Company).Pos + Pop(Convs.Company).Size - new Vector2(2, 6);
            Drag(side, side - new Vector2(0, 70));
            Shot("e5e-shorter");
            Ok("sides: one next to it can be shorter", Math.Abs(Pop(Convs.Company).Size.Y - (w.Height - 70)) < 8, Where(Convs.Company));
            Of(Convs.Company).End = 1;
            Frames(3);

            w.GetType().GetMethod("Tuck", Any)!.Invoke(w, null);
            Frames(6);
            Shot("e6-minimised");
            Ok("sides: minimised along with the chat", !plugin.Panels.All[Convs.Company].Showing || !Pop(Convs.Company).Active);
            w.Open(Convs.Company);
            Frames(6);
            Ok("sides: and opening it brings both back", !w.Tucked && Pop(Convs.Company).Active);

            Drag(Head(Convs.Near), new(860, 420));
            Ok("sides: its name pulls it off", Of(Convs.Near).Beside == DockSide.Middle && Pop(Convs.Near).Pos.X > 700, Where(Convs.Near));
            Put(Of(Convs.Near).Id, 760, 20, 260, 190);
            Drag(Head(Convs.Near), new(w.At.X + 60, w.At.Y + 150), "e7-over-left", false);
            io.AddMouseButtonEvent(0, false);
            Frames(5);
            Shot("e8-left");
            Ok(
                "sides: the left one pushes the chat onto the screen",
                Of(Convs.Near).Beside == DockSide.Left
                    && Pop(Convs.Near).Pos.X >= 0
                    && Math.Abs(Pop(Convs.Near).Pos.X + Pop(Convs.Near).Size.X - w.At.X) < 1,
                Where(Convs.Near)
            );
            plugin.Panels.Separate(Convs.Near);
            Frames(4);
            Put(Of(Convs.Near).Id, 860, 20, 260, 190);
            Drag(Head(Convs.Near), new(w.At.X + 230, w.At.Y + 25));
            Shot("e9-above");
            Ok(
                "sides: and above",
                Of(Convs.Near).Beside == DockSide.Above && Pop(Convs.Near).Pos.Y >= 0 && Pop(Convs.Near).Pos.Y < w.At.Y,
                Where(Convs.Near)
            );

            plugin.Panels.Separate(Convs.Near);
            Frames(4);
            Put(Of(Convs.Near).Id, 860, 20, 260, 190);
            config.Popouts.Remove(Convs.Company);
            plugin.SyncPopouts();
            Frames(4);
            config.Locked = true;
            ImGui.SetWindowPos("x###MurmurMain", start);
            Frames(3);
            Drag(Head(Convs.Near), new(w.At.X + 230, End().Y - 20));
            Ok("sides: a locked chat takes it too", Of(Convs.Near).Beside == DockSide.Below && w.At.Y < start.Y, Where(Convs.Near));
            Drag(Head(Convs.Near), new(760, 40));
            Ok("sides: and goes back to its place without it", w.At == start && config.PushedTo is null, $"{w.At} {start}");
            Put(Of(Convs.Near).Id, 640, 20, 240, 190);
            Drag(Head(Convs.Near), new(End().X + 35, w.At.Y + 130), "f0-just-outside", false);
            Ok("sides: from just outside, over the side tabs", plugin.Panels.OverMain == DockSide.Right, plugin.Panels.OverMain);
            io.AddMousePosEvent(End().X + 70, w.At.Y + 130);
            Frames(3);
            Ok("sides: not from further away", plugin.Panels.OverMain is null, plugin.Panels.OverMain);
            foreach (var (x, y) in new[] { (120f, 70f), (230f, 60f), (320f, 140f), (230f, 220f), (18f, 260f) })
            {
                io.AddMousePosEvent(w.At.X + x, w.At.Y + y);
                Frames(2);
                Ok($"sides: most of the chat puts it back, {x} {y}", plugin.Panels.OverMain == DockSide.Middle, plugin.Panels.OverMain);
            }
            Shot("f1-put-back");
            io.AddMouseButtonEvent(0, false);
            Frames(5);
            Ok("sides: and it is back in the locked chat", config.Popouts.Count == 0, Look());
            config.Locked = false;
            config.Popouts.Clear();
            plugin.SyncPopouts();
            w.Open(Convs.Home);
            ImGui.SetWindowPos("x###MurmurMain", start);
            ImGui.SetWindowSize("x###MurmurMain", new Vector2(wide, tall));
            Frames(5);
            Ok("sides: nothing is left behind", config.Docks.Count == 0 && w.Whole.Size == new Vector2(w.Width, w.Height), Look());
        }

        void TestTabDragging()
        {
            Vector2 Icon(string conv) => w.At + new Vector2(18, 18 + (Rail().IndexOf(conv) * 28));
            Vector2 Size(string conv) => ImGuiP.FindWindowByName(Name(Of(conv).Id)).Size;
            void Let()
            {
                io.AddMouseButtonEvent(0, false);
                Frames(5);
            }
            w.Open(Convs.Company);
            w.Input.SetText("half a thought", 14);
            Frames(2);
            Drag(Icon(Convs.Company), Icon(Convs.Company) + new Vector2(6, 8));
            Ok("tab dragging: a small slip pops nothing out", config.Popouts.Count == 0 && w.View == Convs.Company, Look());
            Drag(Icon(Convs.Company), new(560, 120), "d0-tab-out", false);
            Ok("tab dragging: out of the main window it is a popout", Look() == "fc=fc" && w.View == Convs.Home, Look() + w.View);
            io.AddMousePosEvent(620, 200);
            Frames(3);
            Let();
            var at = At(Convs.Company);
            Ok("tab dragging: it follows the mouse", at.X is > 560 and < 620 && at.Y is > 170 and < 200, at);
            Ok("tab dragging: what was typed goes along", plugin.Panels.All[Convs.Company].Input.Text == "half a thought");
            Put("fc", 460, 20, 260, 190);
            Drag(new(480, 33), new(500, 60), "d1-where-to", false);
            Ok("tab dragging: not over the tabs yet", plugin.Panels.OverMain is null && plugin.Panels.Moving == "fc", plugin.Panels.Moving);
            Let();
            Put("fc", 460, 20, 260, 190);
            Drag(new(480, 33), new(w.At.X + 18, w.At.Y + 150), "d2-over-tabs", false);
            Ok("tab dragging: the tabs say they'll take it", plugin.Panels.OverMain == DockSide.Middle);
            Let();
            Shot("d3-back");
            Ok(
                "tab dragging: dropped there it is back, and open",
                config.Popouts.Count == 0 && config.Docks.Count == 0 && Rail().Contains(Convs.Company) && w.View == Convs.Company,
                Look() + w.View
            );
            Ok("tab dragging: with what was typed", w.Input.Text == "half a thought", w.Input.Text);
            Ok("tab dragging: and ImGui docks nothing", !ImGuiP.FindWindowByName("x###MurmurMain").DockIsActive);
            w.Input.SetText("", 0);
            Drag(Icon(Convs.Company), new(560, 120));
            Put("fc", 460, 20, 260, 190);
            Drag(new(480, 33), w.At + (new Vector2(w.Width, w.Height) / 2), "d2-over-middle", false);
            Ok("tab dragging: so does the middle", plugin.Panels.OverMain == DockSide.Middle);
            Let();
            Ok(
                "tab dragging: also put back from there",
                config.Popouts.Count == 0 && !ImGuiP.FindWindowByName("x###MurmurMain").DockIsActive,
                Look()
            );
            Drag(Icon(Convs.Company), new(560, 120));
            Ok(
                "tab dragging: it comes out as big as before",
                Vector2.Distance(Size(Convs.Company), new(260, 190)) < 2,
                Size(Convs.Company)
            );
            Put("fc", 460, 20, 260, 190);

            Drag(Icon(Convs.Near), new(560, 100));
            Ok("tab dragging: straight into another popout", Look() == "fc=fc+[near]", Look());
            Drag(new(480, 33), new(w.At.X + 18, w.At.Y + 150));
            Ok("tab dragging: one of two goes back alone", string.Join(",", config.Popouts) == Convs.Near, Look());
            Drag(Icon(Convs.Company), new(560, 100));
            Drag(new(600, 33), new(560, 420));
            config.KeepPopped = true;
            Frames(2);
            var before = config.Popouts.Count;
            Drag(Icon(Convs.Company), new(760, 330));
            Ok(
                "tab dragging: one that is out already is brought along",
                config.Popouts.Count == before && At(Convs.Company).X > 690,
                Look()
            );
            config.KeepPopped = false;
            Frames(2);

            var home = w.At + new Vector2(18, 18);
            Drag(home, new(560, 420));
            Ok("tab dragging: Home stays", !config.Popouts.Contains(Convs.Home) && config.Popouts.Count == before, Look());

            var tell = Convs.Tell(Hale, here);
            config.TellWindow = true;
            Drag(Icon(tell), new(860, 60));
            Ok("tab dragging: a tell comes out too", config.Popouts.Contains(tell), Look());
            Put(Of(tell).Id, 760, 20, 240, 190);
            Drag(new(780, 33), new(w.At.X + 18, w.At.Y + 150));
            Ok("tab dragging: and goes back", !config.Popouts.Contains(tell) && Rail().Contains(tell), Look());
            config.TellWindow = false;

            config.Popouts.Clear();
            config.Popouts.Add(Convs.Company);
            plugin.SyncPopouts();
            Frames(4);
            Put(Of(Convs.Company).Id, 460, 20, 260, 190);
            var panel = plugin.Panels.All[Convs.Company];
            ClickOn(480, 33, 1);
            Shot("d4-menu");
            ImGuiP.ClosePopupsOverWindow(ImGuiP.FindWindowByName(Name(Of(Convs.Company).Id)), false);
            Frames(2);
            panel.Input.SetText("later", 5);
            panel.ToggleBox();
            Frames(4);
            Shot("d5-no-box");
            Ok("text box: hidden in one popout", panel is { Typing: false, CanType: true } && !panel.Input.Active);
            ClickOn(480, 33);
            Frames(4);
            Ok(
                "text box: its name types in the main window then",
                w.Input.Active && w.Input.Target.Chan == Chan.FreeCompany,
                w.Input.Target
            );
            w.Input.Rest();
            config.Popouts.Add(Convs.Near);
            plugin.SyncPopouts();
            Frames(4);
            Ok("text box: others keep theirs", plugin.Panels.All[Convs.Near].Typing);
            panel.ToggleBox();
            Frames(3);
            Ok("text box: and back with what was in it", panel.Typing && panel.Input.Text == "later" && config.NoTextBox.Count == 0);
            panel.Input.SetText("", 0);
            config.Popouts.Clear();
            plugin.SyncPopouts();
            w.Open(Convs.Home);
            Frames(4);
        }

        ScrollList();
        void ScrollList()
        {
            for (var i = 0; i < 40; i++)
                Say(XivChatType.Say, "Extra " + (char)('A' + (i % 26)) + (char)('a' + (i / 26)) + "lin", "hi");
            plugin.Duel.IsOpen = true;
            Frames(4);
            ImGui.SetWindowPos(plugin.Duel.WindowName, new Vector2(20, 10));
            ImGui.SetWindowSize(plugin.Duel.WindowName, new Vector2(240, 190));
            Frames(4);
            Shot("c2-other-list");
            var list = ImGui
                .GetCurrentContext()
                .Windows.ToArray()
                .Where(x => !x.IsNull && x.Active && x.ScrollbarY && x.ScrollMax.Y > 0)
                .ToList();
            var got = list.FirstOrDefault(x =>
                System
                    .Text.Encoding.UTF8.GetString(
                        System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(x.Handle->Name)
                    )
                    .Contains("/people")
            );
            Ok("other scroll bars: there is one", !got.IsNull, list.Count);
            if (got.IsNull)
                return;
            var x = got.Pos.X + got.Size.X - 4;
            Drag(new(x, got.Pos.Y + 8), new(x, got.Pos.Y + got.Size.Y + 20), "c3-other-dragged");
            Ok(
                "other scroll bars: near the edge is good enough to drag",
                got.Scroll.Y >= got.ScrollMax.Y - 1,
                $"{got.Scroll.Y}/{got.ScrollMax.Y}"
            );
            plugin.Duel.IsOpen = false;
            Frames(2);
        }

        Say(XivChatType.TellIncoming, Hale, "are you coming tonight?");
        config.Popouts.Clear();
        plugin.SyncPopouts();
        Say(XivChatType.TellIncoming, Miri, "psst");
        Frames(3);
        {
            var miri = Convs.Tell(Miri, here);
            var viewed = w.View;
            ImGui.GetIO().AddMousePosEvent(850, 540);
            w.Open(miri);
            Frames(3);
            Ok("tells: opening one stops its flashing", !plugin.Flashes(miri));
            Say(XivChatType.TellIncoming, Miri, "over here");
            Frames(3);
            Bright();
            Shot("b2-open-in-main");
            Ok("tells: one open in the main window flashes", w.View == miri && plugin.Store.Unread(miri) == 0 && plugin.Flashes(miri));
            Thread.Sleep(2050);
            ImGui.GetIO().AddMousePosEvent(w.At.X + 200, w.At.Y + 120);
            Frames(4);
            Ok("tells: until the mouse is on the window", !plugin.Flashes(miri));
            w.Open(viewed);
            Frames(3);
        }
        config.TellWindow = true;
        plugin.Panels.Gather();
        Frames(5);
        Put("tells", 460, 20, 320, 240);
        Shot("b3-tells");
        Ok(
            "tells: they share a window",
            config.Docks is [{ Tells: true, Id: "tells" }] && config.Docks[0].Tabs().Count() == 2 && !Rail().Exists(Convs.IsTell),
            Look()
        );
        var front = config.Docks[0].Root.Open;
        Say(XivChatType.TellIncoming, Juno, "got a minute?");
        Frames(4);
        Shot("b4-new-tell");
        Ok(
            "tells: a new one adds a tab, without taking over",
            config.Docks[0].Tabs().Count() == 3 && config.Docks[0].Root.Open == front && plugin.Store.Unread(Convs.Tell(Juno, here)) == 1,
            Look()
        );
        Ok("tells: and no note above the chat as well", !Paint.Letters().Contains("Junogotaminute"), plugin.Previews.Up);
        var flashes = 0;
        plugin.FlashGame = () => flashes++;
        Ok("tells: the tab flashes until it's read", plugin.Flashes(Convs.Tell(Juno, here)));
        void Point(float x, float y)
        {
            ImGui.GetIO().AddMousePosEvent(x, y);
            Frames(4);
        }
        void Wait()
        {
            Thread.Sleep(2050);
            Frames(4);
        }
        Point(850, 540);
        Say(XivChatType.TellIncoming, front == Convs.Tell(Hale, here) ? Hale : Miri, "look here");
        Wait();
        Bright();
        Shot("b4-open-tell");
        Ok(
            "tells: the open one has a number until you look",
            plugin.Unseen(front) == 1 && plugin.Store.Unread(front) == 0,
            plugin.Unseen(front)
        );
        foreach (var (name, pulse) in Theme.All.SelectMany(t => new[] { (t.Name, 0f), (t.Name, 1f) }))
        {
            var look = Theme.All.First(t => t.Name == name);
            var contrast = Theme.Contrast(look.On, look.Lit(pulse));
            Ok($"tells: a flashing name can be read in {name}", contrast >= 4.5, contrast);
            contrast = Theme.Contrast(look.Ink, Theme.Mix(look.Bg, look.Accent, Theme.Tint * pulse));
            Ok($"tells: and what is in a flashing window in {name}", contrast >= 4.5, contrast);
        }
        config.FlashWindow = TellFlash.Full;
        Bright();
        Shot("b4-open-tell-full");
        config.FlashWindow = TellFlash.Both;
        Bright();
        Shot("b4-open-tell-both");
        config.Theme = "Paper";
        plugin.Restyle();
        Bright();
        Shot("b4-open-tell-light");
        config.FlashWindow = TellFlash.Outline;
        config.Theme = "Plum";
        plugin.Restyle();
        Ok("tells: an open one flashes too", plugin.Store.Unread(front) == 0 && plugin.Flashes(front));
        Point(620, 140);
        Ok("tells: until you point at it", !plugin.Flashes(front) && plugin.Flashes(Convs.Tell(Juno, here)));
        Say(XivChatType.TellIncoming, front == Convs.Tell(Hale, here) ? Hale : Miri, "still there?");
        Frames(4);
        Ok("tells: with the mouse resting there it still flashes", plugin.Flashes(front));
        Wait();
        Ok("tells: only for a moment", !plugin.Flashes(front));
        Point(850, 540);
        Say(XivChatType.TellIncoming, front == Convs.Tell(Hale, here) ? Hale : Miri, "hello?");
        Say(XivChatType.TellOutgoing, front == Convs.Tell(Hale, here) ? Hale : Miri, "yes!");
        Frames(4);
        Ok("tells: or until you answer", !plugin.Flashes(front));
        config.FlashTells = false;
        Ok("tells: or not", !plugin.Flashes(Convs.Tell(Juno, here)));
        config.FlashTells = true;
        Say(XivChatType.TellIncoming, Juno, "one");
        Ok("tells: the taskbar only if asked", flashes == 0);
        config.FlashTaskbar = true;
        Say(XivChatType.TellIncoming, Juno, "two");
        Say(XivChatType.FreeCompany, Juno, "not a tell");
        Ok("tells: once for each", flashes == 1, flashes);
        config.FlashTaskbar = false;
        w.Focus(new Target(Chan.Tell, 0, Sela, here), "");
        Frames(6);
        Ok(
            "tells: writing to someone new opens their tab",
            config.Docks[0].Root.Open == Convs.Tell(Sela, here)
                && plugin.Panels.All[Convs.Tell(Sela, here)].Input.Active
                && !w.Input.Active,
            Look()
        );
        w.TogglePop(Convs.Tell(Juno, here));
        Frames(4);
        Ok(
            "tells: a closed one is back in the main window",
            Rail().Contains(Convs.Tell(Juno, here)) && config.Docks[0].Find(Convs.Tell(Juno, here)) is null,
            Look()
        );
        Say(XivChatType.TellIncoming, Juno, "hello??");
        Frames(4);
        Ok("tells: until they write again", config.Docks[0].Find(Convs.Tell(Juno, here)) is not null, Look());
        var juno = Convs.Tell(Juno, here);
        var had = plugin.Store.Get(juno).Count;
        w.ClosePop(juno);
        Frames(4);
        Ok(
            "tells: closing the popout closes the tell",
            !Rail().Contains(juno) && config.Docks[0].Find(juno) is null && plugin.Store.Get(juno).Count == had,
            Look()
        );
        plugin.Store.Add(
            new ChatMessage
            {
                Time = DateTime.Now.AddDays(-1),
                Type = XivChatType.TellIncoming,
                Conv = juno,
                Name = Juno,
                World = here,
                Body = [],
                Text = "old",
                Old = true,
            }
        );
        Ok("tells: saved messages don't bring it back", !plugin.Store.Tells.Contains(juno));
        Say(XivChatType.TellIncoming, Juno, "still there?");
        Frames(4);
        Ok("tells: a new one does", config.Docks[0].Find(juno) is not null && config.ClosedTells.Count == 0, Look());

        var pane = (PanelWindow)
            ((System.Collections.IDictionary)typeof(Panels).GetField("windows", Any)!.GetValue(plugin.Panels)!)[config.Docks[0].Id]!;
        var (full, spot) = (pane.DrawnSize, pane.At);
        config.PinnedTools = ["find", "hide", "fold"];
        Frames(2);
        ClickOn(spot.X + full.X - 81, spot.Y + 13);
        Frames(5);
        Shot("b4-folded");
        Ok(
            "folding: only the tabs are left",
            config.Docks[0].Folded && pane.DrawnSize.Y is > 20 and < 34 && pane.DrawnSize.X == full.X,
            pane.DrawnSize
        );
        Thread.Sleep(520);
        var waiting = plugin.Store.Unread(juno);
        Say(XivChatType.TellIncoming, Juno, "psst");
        Frames(4);
        Shot("b4-folded-new");
        Ok(
            "folding: new messages count and don't open it",
            config.Docks[0].Folded && plugin.Store.Unread(juno) == waiting + 1,
            plugin.Store.Unread(juno)
        );
        ClickOn(spot.X + 30, spot.Y + 13);
        Frames(6);
        Ok(
            "folding: clicking a tab opens it again",
            !config.Docks[0].Folded && Vector2.Distance(pane.DrawnSize, full) < 2 && pane.At == spot,
            pane.DrawnSize
        );
        ClickOn(spot.X + full.X - 81, spot.Y + 13);
        Frames(5);
        w.Open(juno);
        Frames(6);
        Ok("folding: so does opening someone in it", !config.Docks[0].Folded && config.Docks[0].Root.Open == juno, Look());
        ClickOn(spot.X + full.X - 81, spot.Y + 13);
        Frames(5);
        ClickOn(spot.X + full.X - 35, spot.Y + 13);
        Frames(5);
        Ok("folding: and the button", Vector2.Distance(pane.DrawnSize, full) < 2, pane.DrawnSize);
        config.PinnedTools = null;
        TestMinimising(pane, juno);
        w.Open(Convs.Tell(Sela, here));
        Frames(4);
        w.Input.SetTarget(Target.Say);
        w.Focus(null, "");
        Frames(3);
        Type("half a line");
        Say(XivChatType.TellIncoming, "Corin Bly", "hi");
        Frames(4);
        Ok("tells: what you're typing elsewhere is left alone", w.Input.Text == "half a line" && w.Input.Active, w.Input.Text);
        w.Input.SetText("", 0);
        for (var i = 0; i < 20; i++)
        {
            Say(XivChatType.TellIncoming, "Guest " + (char)('A' + i) + "lpha", "hi");
            Frames(2);
        }
        Frames(3);
        Shot("b5-many");
        Ok("tells: only so many at once", config.Docks[0].Tabs().Count() == 12, config.Docks[0].Tabs().Count());
        var theme = plugin.Theme;
        Ok(
            "your own messages take the colour of their channel",
            theme.Mine(Convs.Near, XivChatType.Say) == theme.Accent
                && theme.Mine(Convs.Near, XivChatType.Shout) == theme.Colour("", XivChatType.Shout)
                && new[] { Convs.Party, Convs.Company, "ls1", "cw1", "tell:x" }.All(k => theme.Mine(k, XivChatType.Say) == theme.Colour(k))
        );
        foreach (var one in Theme.All)
        foreach (var conv in new[] { Convs.Party, Convs.Company, "ls1", "cw1", "tell:x", Convs.Novice })
        {
            var back = one.Bubble(conv);
            var least = one.NameSet.Min(c => Theme.Contrast(c, back) / Theme.Contrast(c, one.Raise));
            var text = Theme.Contrast(one.Colour(conv), back);
            Ok($"{one.Name}: names on {conv} are as readable as in Say", least > 0.93f, least);
            Ok($"{one.Name}: {conv} text is readable on its bubble", text > 4.5f && back != one.Raise, text);
        }
        Ok(
            "text on a light colour is dark, on a dark one white",
            Theme.InkOn(0xFFF0DC8F) != 0xFFFFFFFF && Theme.InkOn(0xFF79640B) == 0xFFFFFFFF
        );
        Ok(
            "tells: names stay readable",
            Paint.Letters().Contains("Sela") && new[] { "Guest1", "Corin1" }.Any(Paint.Letters().Contains),
            Paint.Letters()
        );
        ClickOn(500, 100);
        io.AddMousePosEvent(600, 33);
        Frames(2);
        for (var i = 0; i < 30; i++)
        {
            io.AddMouseWheelEvent(0, -1);
            Frames(1);
        }
        Frames(2);
        Shot("b5b-scrolled");
        var last = config.Docks[0].Root.Tabs[^1];
        // The plus is at the very end.
        ClickOn(650, 33);
        Frames(3);
        Ok("tells: scrolling reaches the last one", config.Docks[0].Root.Open == last, config.Docks[0].Root.Open);
        w.Open(config.Docks[0].Root.Tabs[0]);
        Frames(4);
        Shot("b5c-first");
        TestArrows(config.Docks[0]);
        w.Open(config.Docks[0].Root.Tabs[0]);
        Frames(4);
        Ok("tells: the open one is always in sight", config.Docks[0].Root.Scroll < 20, config.Docks[0].Root.Scroll);
        plugin.HideNames(true);
        Frames(3);
        Ok("tells: no names while they're hidden", !Paint.Letters().Contains("Alpha") && !Paint.Letters().Contains("Sela"), "");
        plugin.HideNames(false);
        Frames(3);
        config.TellWindow = false;
        config.Popouts.Clear();
        plugin.SyncPopouts();
        Frames(3);
        plugin.Settings.IsOpen = true;
        Frames(4);
        SettingsPage("Tells");
        Shot("b6-settings");
        void Pick(string name)
        {
            var at = LineOf(name);
            ClickOn(at.X + 8, at.Y + 9);
            Frames(5);
        }
        Pick("Onepopout");
        Ok("tells: the setting turns it on", config.TellWindow && config.Docks.Count == 1 && config.Docks[0].Tells, Look());
        Pick("Ownpopouts");
        Ok(
            "tells: a popout each opens none by itself",
            config is { TellWindow: true, TellsEach: true } && !config.Popouts.Exists(Convs.IsTell),
            Look()
        );
        Shot("b6-settings-each");
        var many = Enumerable.Range(0, 8).Select(i => $"{(char)('A' + i)}bby Marsh").ToList();
        foreach (var name in many.Take(3))
            Say(XivChatType.TellIncoming, name, "are you around?");
        Frames(6);
        var own = many.ConvertAll(n => Convs.Tell(n, here));
        Vector2 Spot(string t) => ImGuiP.FindWindowByName(Name(DockOf(t)!.Id)).Pos;
        Dock? DockOf(string t) => config.Docks.Find(d => d.Find(t) is not null);
        Ok(
            "tells: one each",
            own.Take(3).All(t => DockOf(t) is { Tells: false } d && d.Tabs().Count() == 1),
            Look() + " " + string.Join(",", config.Popouts)
        );
        Ok("tells: those aren't in the sidebar as well", !own.Take(3).Any(Rail().Contains), string.Join(",", Rail()));
        Ok(
            "tells: every window's name is in sight",
            Spot(own[1]).Y >= Spot(own[0]).Y + 20 && Spot(own[2]).Y >= Spot(own[1]).Y + 20 && Spot(own[2]).X == Spot(own[0]).X,
            $"{Spot(own[0])} {Spot(own[1])} {Spot(own[2])}"
        );
        plugin.Settings.IsOpen = false;
        Frames(3);
        Shot("b6-each");
        plugin.Settings.IsOpen = true;
        foreach (var name in many.Skip(3))
            Say(XivChatType.TellIncoming, name, "are you around?");
        Frames(6);
        Ok(
            "tells: not more than six, the oldest go back to the tabs",
            config.Popouts.Count(Convs.IsTell) == 6
                && DockOf(own[7]) is not null
                && DockOf(own[0]) is null
                && plugin.Store.Tells.Contains(own[0]),
            string.Join(",", config.Popouts)
        );
        w.Open(own[0]);
        Frames(5);
        Ok("tells: opening one from the tabs gives it a popout", DockOf(own[0]) is { Tells: false } && w.View != own[0], Look());
        SettingsPage("Tells");
        Pick("Owntabs");
        Ok("tells: from each to the tabs", !config.TellWindow && !config.Popouts.Exists(Convs.IsTell), Look());
        Pick("Ownpopouts");
        Say(XivChatType.TellIncoming, many[7], "still there?");
        Frames(5);
        Pick("Onepopout");
        Ok(
            "tells: from each to one",
            DockOf(own[7]) is { Tells: true } && config.Docks.Count(d => d.Tabs().Any(Convs.IsTell)) == 1,
            Look()
        );
        Pick("Owntabs");
        Ok("tells: and off, which puts them back", !config.TellWindow && !config.Popouts.Exists(Convs.IsTell), Look());
        var someone = plugin.Store.Tells.First();
        w.Open(Convs.Home);
        w.Open(someone);
        Frames(5);
        Ok("tells: opening one stays in the main window then", w.View == someone && !plugin.IsPopped(someone), Look());
        config.TellWindow = false;
        config.Popouts.Clear();
        plugin.SyncPopouts();
        plugin.Settings.IsOpen = false;
        Frames(2);
    }
}
