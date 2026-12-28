using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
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
        Say(XivChatType.TellIncoming, name, "are you around?");
        Frames(30);
        Shot("c3-minimised-tell");
        Ok("minimise: a tell counts on it and doesn't open it", dock.Small && dock.Tabs().Sum(plugin.Store.Unread) == before + 1);
        Ok("minimise: and pops up", plugin.Previews.Up == 1, plugin.Previews.Up);
        plugin.Previews.Drop(_ => true);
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
        Ok("tells: the tab flashes until it's read", plugin.Flashes(Convs.Tell(Juno, here)) && !plugin.Flashes(front));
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
        ClickOn(675, 33);
        Frames(3);
        Ok("tells: scrolling reaches the last one", config.Docks[0].Root.Open == last, config.Docks[0].Root.Open);
        w.Open(config.Docks[0].Root.Tabs[0]);
        Frames(4);
        Shot("b5c-first");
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
        SettingsPage("Tabs");
        Shot("b6-settings");
        var tick = LineOf("Alltellsinonewindow");
        ClickOn(tick.X - 12, tick.Y + 9);
        Frames(5);
        Ok("tells: the setting turns it on", config.TellWindow && config.Docks.Count == 1 && config.Docks[0].Tells, Look());
        config.TellWindow = false;
        config.Popouts.Clear();
        plugin.SyncPopouts();
        plugin.Settings.IsOpen = false;
        Frames(2);
    }
}
