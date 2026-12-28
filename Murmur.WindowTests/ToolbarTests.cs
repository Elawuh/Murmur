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
        ("names", "Hidenames,"),
        ("fold", "Showonlypinnedbuttons"),
        ("unfold", "Showeverybutton"),
    ];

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
        Ok("toolbar: everything is there at first", Ids(all) == "find hide only duel afk logs names fold", Ids(all));
        Shot("74-toolbar");
        Click(all["duel"], 1);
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
        Click(few["duel"], 1);
        few = Row();
        Ok("toolbar: a right-click unpins", Ids(few) == "find hide unfold", Ids(few));
        Click(few["unfold"]);
        all = Row();
        Ok("toolbar: and all are back", Ids(all) == "find hide only duel afk logs names fold", Ids(all));

        ImGui.SetWindowSize("Murmur###MurmurMain", new Vector2(10, 10));
        Frames(4);
        var narrow = Row();
        Ok("toolbar: a narrow chat goes without the logs", narrow.ContainsKey("names") && !narrow.ContainsKey("logs"), Ids(narrow));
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
        config.HideNative = false;
        config.PinnedTools = null;
        w.Open(Convs.Home);
        plugin.Previews.Drop(_ => true);
        Clear();
        Frames(3);
    }
}
