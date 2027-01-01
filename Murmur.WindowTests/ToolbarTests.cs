using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    private static readonly (string Id, string Tip)[] ToolTips =
    [
        ("find", "Searchmessages"),
        ("hide", "Hidethechat"),
        ("only", "Showonlyoneplayer"),
        ("duel", "Deathroll"),
        ("afk", "Markyourselfasaway"),
        ("logs", "Chatlogs"),
        ("names", "Hidenames"),
        ("lock", "Lockthiswindow"),
        ("fold", "Showonlypinnedbuttons"),
        ("unfold", "Showeverybutton"),
    ];

    private void TestShrinking(Action hide)
    {
        var w = plugin.Window;
        plugin.Config.Animate = true;
        w.Open(Convs.Home);
        w.Focus(null, "");
        Frames(3);
        Clear();
        var full = Paint.Find("Home")!.Value;
        hide();
        var (small, halfway) = (Vector2.Zero, false);
        for (var i = 0; i < 40 && !w.Tucked; i++)
        {
            if (Paint.Find("Home") is { } now)
                small = now;
            if (!halfway && small.Y > full.Y + 40)
            {
                halfway = true;
                Shot("76-shrinking");
            }
            Frames(1);
        }
        Ok("shrink: the chat goes down towards the bubble", w.Tucked && small.Y > full.Y + 40, (full, small));
        Frames(2);
        w.Focus(null, "");
        Frames(3);
        Ok("shrink: typing works before it is back", w.Away && w.Input.Active);
        Type("quick");
        for (var i = 0; i < 40 && w.Away; i++)
            Frames(1);
        Frames(1);
        Ok("shrink: comes back as it was", !w.Away && Paint.Find("Home") == full, Paint.Find("Home"));
        Ok("shrink: nothing typed is lost", Text() == "quick", Text());
        hide();
        w.Focus(null, "");
        Frames(1);
        for (var i = 0; i < 40; i++)
            Frames(1);
        Ok("shrink: Enter turns it round halfway", w is { Tucked: false, Away: false } && w.Input.Active);
        plugin.Config.Animate = false;
        Clear();
    }

    private void TestToolbar()
    {
        var (w, config) = (plugin.Window, plugin.Config);
        config.Popouts.Clear();
        plugin.SyncPopouts();
        config.HideNames = false;
        plugin.Save();
        ImGui.SetWindowPos("Murmur###MurmurMain", new Vector2(20, 220));
        ImGui.SetWindowSize("Murmur###MurmurMain", new Vector2(400, 285));
        w.Open(Convs.Home);
        w.Focus(null, "");
        Frames(4);
        Clear();

        // What each button along the top says, from right to left.
        Dictionary<string, Vector2> Row()
        {
            var found = new Dictionary<string, Vector2>();
            for (var x = w.At.X + w.Width - 14; x > w.At.X + 90; x -= 12)
            {
                ImGui.GetIO().AddMousePosEvent(x, w.At.Y + 15);
                Frames(2);
                foreach (var (id, tip) in ToolTips)
                    if (Paint.Letters().Contains(tip))
                        found.TryAdd(id, new Vector2(x, w.At.Y + 15));
            }
            ImGui.GetIO().AddMousePosEvent(700, 60);
            Frames(2);
            return found;
        }
        void Click(Vector2 at, int button = 0) => ClickOn(at.X, at.Y, button);
        string Ids(Dictionary<string, Vector2> row) => string.Join(' ', row.Keys);

        var all = Row();
        Ok("toolbar: everything is there at first", Ids(all) == "find hide only duel afk logs names lock fold", Ids(all));
        Shot("74-toolbar");
        void Choose(Vector2 at, string what)
        {
            Click(at, 1);
            Frames(3);
            var line = LineOf(what);
            ClickOn(line.X + 6, line.Y + 7);
            Frames(3);
        }

        Click(all["duel"], 1);
        Frames(3);
        Shot("74e-toolbar-menu");
        ClickOn(W - 3, 3);
        Choose(all["duel"], "Pin");
        Ok("toolbar: a right-click pins and does nothing else", config.PinnedTools!.Contains("duel") && !plugin.Duel.IsOpen);
        Click(all["fold"]);
        var few = Row();
        Ok("toolbar: folded, only the pinned ones stay", config.ToolsFolded && Ids(few) == "find hide duel unfold", Ids(few));
        Shot("74b-toolbar-folded");
        plugin.HideNames(true);
        Frames(3);
        var lit = few["duel"];
        Click(new Vector2(few["unfold"].X, lit.Y));
        Ok("toolbar: one that is switched on stays too, to switch it off", !config.HideNames);
        Choose(few["duel"], "Unpin");
        few = Row();
        Ok("toolbar: a right-click unpins", Ids(few) == "find hide unfold", Ids(few));
        Click(few["unfold"]);
        all = Row();
        Ok("toolbar: and all are back", Ids(all) == "find hide only duel afk logs names lock fold", Ids(all));

        Choose(all["logs"], "Remove");
        Choose(all["only"], "Remove");
        var less = Row();
        Ok("toolbar: ones you don't want can go", Ids(less) == "find hide duel afk names lock fold", Ids(less));
        Click(less["afk"], 1);
        Frames(3);
        var add = LineOf("Addback");
        ClickOn(add.X + 6, add.Y + 7);
        Frames(20);
        Shot("74g-toolbar-add");
        var one = LineOf("Showoneplayer");
        ClickOn(one.X + 6, one.Y + 7);
        Ok("toolbar: and be added back from the same menu", !config.HiddenTools.Contains("only"), string.Join(" ", config.HiddenTools));
        config.HiddenTools.Add("only");
        config.HiddenTools.AddRange(["through", "lock"]);
        (config.ClickThrough, config.Locked) = (true, true);
        Frames(3);
        Ok("toolbar: clicking through keeps its way back", w.At != default && Shown("through") && !Shown("lock"));
        (config.ClickThrough, config.Locked) = (false, false);
        Frames(3);
        Ok("toolbar: only while it's on", !Shown("through"));
        config.HiddenTools.Add("find");
        Ok("toolbar: no search button", !Shown("find"));
        w.Search.Start();
        Frames(3);
        Ok("toolbar: but one to leave a search", Shown("find"));
        w.Search.Close();
        Frames(3);
        SettingsPage("Window", true);
        ImGui.GetIO().AddMousePosEvent(400, 400);
        for (var i = 0; i < 12 && !Paint.Letters().Contains("Chatlogs"); i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, -1);
            Frames(2);
        }

        ImGui.GetIO().AddMouseWheelEvent(0, -1);
        Frames(3);
        var back = LineOf("Chatlogs");
        ClickOn(back.X + 6, back.Y + 8);
        Ok("toolbar: back on in the settings", !config.HiddenTools.Contains("logs") && config.HiddenTools.Contains("only"));
        Shot("74f-toolbar-settings");
        plugin.Settings.IsOpen = false;
        config.HiddenTools.Clear();
        Frames(3);

        bool Shown(string id)
        {
            var row = w.GetType().GetField("row", Any)!.GetValue(w)!;
            var tools = (IEnumerable<Murmur.UI.Tool>)w.GetType().GetMethod("Tools", Any)!.Invoke(w, null)!;
            return tools.Any(o => o.Id == id && !(bool)row.GetType().GetMethod("Removed", Any)!.Invoke(row, [o, true])!);
        }

        void DragTo(Vector2 from, Vector2 to)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 10; i++)
            {
                io.AddMousePosEvent(from.X + ((to.X - from.X) * i / 10), from.Y);
                Frames(1);
            }
            Frames(2);
            io.AddMouseButtonEvent(0, false);
            Frames(3);
        }
        var place = w.At;
        DragTo(all["names"], all["only"]);
        var moved = Row();
        Ok("toolbar: dragging one moves it", Ids(moved) == "find hide names only duel afk logs lock fold", Ids(moved));
        Ok("toolbar: without pressing it or moving the window", !config.HideNames && w.At == place, w.At);
        DragTo(moved["hide"], moved["afk"]);
        moved = Row();
        Ok("toolbar: the other way as well", Ids(moved) == "find names only duel afk hide logs lock fold" && !w.Tucked, Ids(moved));
        Shot("74d-toolbar-order");
        Click(moved["fold"]);
        few = Row();
        Ok("toolbar: folded, the order stays", Ids(few) == "find hide unfold", Ids(few));
        DragTo(few["find"], few["hide"]);
        Click(Row()["unfold"]);
        moved = Row();
        Ok("toolbar: dragging among the pinned ones works", Ids(moved) == "names only duel afk hide find logs lock fold", Ids(moved));
        config.ToolOrder!.Remove("duel");
        Frames(2);
        moved = Row();
        Ok("toolbar: a new one goes where it would be", config.ToolOrder.Contains("duel") && moved.ContainsKey("duel"), Ids(moved));
        config.ToolOrder = null;
        Frames(2);

        ImGui.SetWindowSize("Murmur###MurmurMain", new Vector2(10, 10));
        Frames(4);
        var narrow = Row();
        Ok("toolbar: a narrow chat goes without the logs", narrow.ContainsKey("duel") && !narrow.ContainsKey("logs"), Ids(narrow));
        Shot("74c-toolbar-narrow");
        ImGui.SetWindowSize("Murmur###MurmurMain", new Vector2(400, 285));
        Frames(4);

        var native = (NativeChat)typeof(Plugin).GetField("native", Any)!.GetValue(plugin)!;
        List<bool> shown = [];
        native.Set = shown.Add;
        config.HideNative = true;
        Frames(3);
        shown.Clear();
        w.Focus(null, "");
        Frames(3);
        Type("half a thought");
        Click(Row()["hide"]);
        Frames(6);
        Ok("hide: the chat is away and nothing is being typed", w.Tucked && !w.CanFocus && !w.Input.Active);
        Ok("hide: the game's chat stays away as well", w.Ready && !shown.Contains(true));
        Say(XivChatType.Say, "Juno Farrow", "just talking");
        Frames(4);
        Ok("hide: ordinary talk doesn't pop up", plugin.Previews.Up == 0, plugin.Previews.Up);
        Say(XivChatType.TellIncoming, "Hale Winter", "are you there?");
        for (var until = DateTime.Now.AddSeconds(0.7); DateTime.Now < until; )
            Frames(1);
        Ok("hide: a tell does", plugin.Previews.Up == 1, plugin.Previews.Up);
        ImGui.GetIO().AddMousePosEvent(700, 60);
        Frames(3);
        Shot("75-hidden");
        w.OpenPlayer("Hale Winter", "Gilgamesh");
        Frames(4);
        Ok("hide: the player menu still opens for popouts", Paint.Letters().Contains("Sendatell") && w.Tucked);
        ClickOn(W - 3, 3);
        ClickOn(plugin.Bubble.At.X + 16, plugin.Bubble.At.Y + 26);
        Frames(4);
        Ok("hide: a click on the bubble brings it back", !w.Tucked && w.CanFocus && Text() == "half a thought", Text());

        Click(Row()["hide"]);
        Frames(4);
        w.Focus(null, "");
        Frames(4);
        Ok("hide: so does Enter, ready to type", w is { Tucked: false, CanFocus: true } && w.Input.Active);
        Click(Row()["hide"]);
        Frames(4);
        plugin.ToggleShown();
        Frames(4);
        Ok("hide: and /murmur", w is { Tucked: false, CanFocus: true } && config.Shown);
        Click(Row()["hide"]);
        Frames(4);
        w.Answer(Convs.Tell("Hale Winter", "Gilgamesh"));
        Frames(4);
        Ok("hide: and answering a tell", !w.Tucked && w.Input.Target.Name == "Hale Winter" && w.Input.Active);

        TestShrinking(() => Click(Row()["hide"]));
        config.HideNative = false;
        config.PinnedTools = null;
        w.Open(Convs.Home);
        plugin.Previews.Drop(_ => true);
        Clear();
        Frames(3);
    }
}
