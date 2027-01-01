using System.Collections.ObjectModel;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.Text;
using Newtonsoft.Json;

public sealed unsafe partial class WindowTests
{
    private void TestActions()
    {
        var (w, config, before) = (plugin.Window, plugin.Config, Svc.Commands);
        var known = new Dictionary<string, IReadOnlyCommandInfo>
        {
            ["/murmur"] = new CommandInfo((_, _) => { }) { HelpMessage = Plugin.Help },
            ["/sunbun"] = new CommandInfo((_, _) => { }) { HelpMessage = "Its window" },
            ["/shy"] = new CommandInfo((_, _) => { }) { AllowedInMacros = false },
        };
        var property = typeof(Svc).GetProperties(Any).Single(p => p.PropertyType == typeof(ICommandManager));
        property.SetValue(
            null,
            Fake.Of<ICommandManager>(
                ("get_Commands", _ => new ReadOnlyDictionary<string, IReadOnlyCommandInfo>(known)),
                ("AddHandler", a => known.TryAdd((string)a![0]!, (CommandInfo)a[1]!)),
                ("RemoveHandler", a => known.Remove((string)a![0]!))
            )
        );
        List<string> played = [];
        plugin.Commands.Play = lines => played = lines.ConvertAll(Encoding.UTF8.GetString);
        plugin.Commands.Locked = plugin.Commands.InMacro = () => false;
        config.Commands.Clear();
        config.Bar.Clear();
        w.Open(Convs.Home);
        w.Input.SetTarget(Target.Say);
        Frames(3);

        List<string> Sent(Action doing)
        {
            var had = sent.Count;
            played = [];
            doing();
            Frames(3);
            return sent.Skip(had).Concat(played).ToList();
        }

        void Is(string what, List<string> got, params string[] wanted) =>
            Ok("actions: " + what, got.SequenceEqual(wanted), string.Join("|", got));

        var hug = new CustomCommand { Name = "hug2", Text = "/sunbun hug" };
        var chain = new CustomCommand { Name = "helloall", Text = "hello <text>\n/wait 2\n/wave" };
        config.Commands.AddRange([hug, chain]);
        Is("one line is another name for a command", Sent(() => plugin.Commands.Run(hug, Target.Say)), "/sunbun hug");
        plugin.Commands.Locked = () => true;
        Is("which a running macro doesn't hold up", Sent(() => plugin.Commands.Run(hug, Target.Say)), "/sunbun hug");
        plugin.Commands.Locked = () => false;
        Is("what is typed after it goes along", Sent(() => plugin.Commands.Run(hug, Target.Say, "tight")), "/sunbun hug tight");
        Is(
            "or where it was put, in a chain",
            Sent(() => plugin.Commands.Run(chain, new Target(Chan.Party), "Juno")),
            "/party hello Juno",
            "/wait 2",
            "/wave"
        );
        chain.Text = "hello\n/wave";
        Ok(
            "actions: one without a place for it says so",
            plugin.Commands.Run(chain, Target.Say, "Juno") == "/helloall doesn't take any text."
        );
        chain.Text = "hello\n/shy now";
        Ok(
            "actions: a command its plugin keeps out of macros",
            plugin.Commands.Problem(chain, Target.Say) == "Line 2: its plugin doesn't allow /shy in macros.",
            plugin.Commands.Problem(chain, Target.Say)
        );
        chain.Text = "/shy now";
        Ok("actions: which works by itself", plugin.Commands.Problem(chain, Target.Say) is null);
        chain.Text = "hello\n/wave";

        w.Input.Focus();
        Frames(4);
        Clear();
        Type("/hug2 again");
        Press(ImGuiKey.Escape);
        w.Input.Focus();
        Frames(4);
        Is("typed in the chat", Sent(() => Press(ImGuiKey.Enter)), "/sunbun hug again");
        Clear();

        PluginHelp.Forget();
        config.Layouts.Add(new SavedLayout { Name = "Raid night" });
        List<string> Offered(string typed)
        {
            w.Input.Focus();
            Frames(4);
            Clear();
            Type(typed);
            Frames(4);
            var all = Items().Select(i => i.Label).ToList();
            if (typed == "/murmur ")
                Shot("bar0-suggest");
            Clear();
            return all;
        }
        Ok(
            "actions: Murmur's own shortcuts are suggested",
            Offered("/murmur ") is var own
                && new[] { "config", "help", "actions", "logs", "note", "names", "through", "roll", "reset", "start", "layout" }.All(
                    own.Contains
                )
                && own.Count == 11,
            string.Join("|", own)
        );
        Is("and the layouts by name", Offered("/murmur layout "), "Raid night");
        TestGoingOn();
        Ok("actions: said shortly in the list", plugin.Actions.Commands().First(c => c.Name == "/murmur").Detail == "Show or hide Murmur");
        config.Layouts.Clear();
        PluginHelp.Forget();

        plugin.Actions.Prepare();
        plugin.Commands.Register();
        Ok("actions: the game and other plugins know them", known.ContainsKey("/hug2") && known.ContainsKey("/helloall"));
        Ok("actions: and they still work here", plugin.Commands.Find("/hug2") == hug && plugin.Commands.Problem(hug, Target.Say) is null);
        void Call(string name, string after) => ((CommandInfo)known[name]).Handler(name, after);
        Is("run from a macro", Sent(() => Call("/hug2", "")), "/sunbun hug");
        plugin.Commands.InMacro = () => true;
        Is("but not several lines inside one", Sent(() => Call("/helloall", "")));
        Is("one line does", Sent(() => Call("/hug2", "")), "/sunbun hug");
        plugin.Commands.InMacro = () => false;
        typeof(Murmur.UI.ChatInput).GetField("errorUntil", Any)!.SetValue(w.Input, default(DateTime));
        hug.Name = "sunbun";
        plugin.Commands.Register();
        Ok(
            "actions: another plugin's is left alone",
            !known.ContainsKey("/hug2") && ((CommandInfo)known["/sunbun"]).HelpMessage == "Its window"
        );
        hug.Name = "hug2";
        plugin.Commands.Register();

        List<string> aimed = [];
        plugin.Commands.Near = (name, _) => name == "Juno Farrow";
        plugin.Commands.Aim = (name, _) =>
        {
            aimed.Add(name);
            return true;
        };
        w.OpenPlayer("Juno Farrow", "Gilgamesh");
        Frames(4);
        Ok("actions: not in the name menu unasked", Paint.Letters().Contains("Addtofavourites") && !Paint.Letters().Contains("Actions"));
        ClickOn(W - 3, 3);
        hug.OnNames = true;
        w.OpenPlayer("Juno Farrow", "Gilgamesh");
        Frames(4);
        Choose("Actions");
        Frames(20);
        Shot("bar1-names");
        Is("run on someone from their name", Sent(() => Choose("/hug2")), "/sunbun hug");
        Ok("actions: with them targeted", aimed is ["Juno Farrow"]);
        ClickOn(W - 3, 3);
        w.OpenPlayer("Sela Marsh", "Gilgamesh");
        Frames(4);
        Ok("actions: only for people nearby", Paint.Letters().Contains("Addtofavourites") && !Paint.Letters().Contains("Actions"));
        ClickOn(W - 3, 3);

        TestBar(Sent);
        TestArrowButtons();
        TestWhoseButtons();
        TestMacroBuilder();
        TestSteps();

        config.Commands.Clear();
        config.Bar.Clear();
        plugin.Commands.Register();
        Ok("actions: gone again with the last one", known.Count == 3, string.Join(" ", known.Keys));
        property.SetValue(null, before);
        plugin.ActionEditor.IsOpen = false;
        Clear();
        Frames(3);
    }

    private Vector2 ToolAt(string tip)
    {
        var w = plugin.Window;
        for (var x = w.At.X + w.Width - 14; x > w.At.X + 60; x -= 12)
        {
            ImGui.GetIO().AddMousePosEvent(x, w.At.Y + 15);
            Frames(2);
            if (Paint.Letters().Contains(tip))
                return new Vector2(x, w.At.Y + 15);
        }

        return default;
    }

    private void Choose(string letters, int button = 0)
    {
        var at = LineOf(letters);
        ClickOn(at.X + 6, at.Y + 7, button);
        Frames(5);
    }

    // Taking a command that has more to it shows what can come after it, without another Tab.
    private void TestGoingOn()
    {
        var (config, input) = (plugin.Config, plugin.Window.Input);
        void Start(string typed)
        {
            input.Focus();
            Frames(4);
            Clear();
            Type(typed);
            Frames(4);
        }

        bool Options() => Items().Any(i => i.Label == "logs") && Items().Any(i => i.Label == "help");
        Start("/murm");
        Press(ImGuiKey.Tab);
        Frames(4);
        Shot("bar0b-goes-on");
        Ok("going on: Tab shows its arguments", input.Text == "/murmur " && Options(), $"{input.Text}|{List()}");
        Type("lo");
        Frames(3);
        Press(ImGuiKey.Tab);
        Frames(4);
        Ok("going on: the last one ends it", input.Text == "/murmur logs" && List() == 0, $"{input.Text}|{List()}");

        Start("/murm");
        Press(ImGuiKey.Tab);
        Frames(4);
        Press(ImGuiKey.Tab);
        Frames(4);
        Ok("going on: Tab again takes the first", input.Text.StartsWith("/murmur ") && input.Text.Length > 8, input.Text);

        Start("/murm");
        var row = LineOf("Showorhide");
        ClickOn(row.X - 60, row.Y + 7);
        Frames(6);
        Ok("going on: after a click too", input.Text == "/murmur " && Options(), $"{input.Text}|{List()}");

        config.Suggests = false;
        Start("/murm");
        Press(ImGuiKey.Tab);
        Frames(4);
        Ok("going on: and with autocomplete off", input.Text == "/murmur " && Options(), $"{input.Text}|{List()}");
        config.Suggests = true;

        Start("/sunbu");
        Press(ImGuiKey.Tab);
        Frames(4);
        Ok("going on: nothing where there is nothing", input.Text == "/sunbun " && List() == 0, $"{input.Text}|{List()}");
        Clear();

        // The same in the boxes of the editor.
        plugin.ActionEditor.NewButton();
        Frames(4);
        Choose("Amessageora/command");
        Type("/murm");
        Frames(3);
        Press(ImGuiKey.Tab);
        Frames(5);
        Shot("bar0c-goes-on-editor");
        var offered = (Completer.Result)plugin.ActionEditor.GetType().GetField("offers", Any)!.GetValue(plugin.ActionEditor)!;
        Ok("going on: in the editor as well", offered.Items.Any(i => i.Label == "logs"), offered.Items.Count);
        config.Bar.RemoveAll(b => b.Line.StartsWith("/murmur"));
        plugin.ActionEditor.IsOpen = false;
        Frames(3);
    }

    private void TopTab(string name)
    {
        Frames(2);
        var at = Paint.FindAll(name).OrderBy(p => p.Y).FirstOrDefault(new Vector2(5, 5));
        ClickOn(at.X + 8, at.Y + 8);
        Frames(4);
    }

    private void TestBar(Func<Action, List<string>> sentBy)
    {
        var (w, config) = (plugin.Window, plugin.Config);
        void Is(string what, List<string> got, params string[] wanted) =>
            Ok("bar: " + what, got.SequenceEqual(wanted), string.Join("|", got));

        Ok("bar: the actions aren't on it", ToolAt("Actionsandmacros") == default);
        plugin.Settings.IsOpen = true;
        Frames(4);
        TopTab("Actions");
        Shot("bar2j-tab");
        Ok("settings: a tab has the actions", plugin.ActionEditor.IsOpen);
        plugin.ActionEditor.IsOpen = plugin.Settings.IsOpen = false;
        Frames(3);
        plugin.Run("help");
        Frames(4);
        TestFeatures();
        plugin.Settings.IsOpen = false;
        TestTopTabs();
        plugin.Run("help");
        Frames(4);
        Choose("Commandsandtips");
        Shot("bar2f-help");
        Ok(
            "help: a command opens it",
            Paint.Letters() is var page && page.Contains("Goodtoknow") && page.Contains("/murmurroll"),
            Paint.Letters()
        );
        Choose("/murmurlogs");
        Ok("help: a click runs one", plugin.Logs.IsOpen);
        plugin.Logs.IsOpen = false;
        Choose("What'snew");
        Shot("bar2g-news");
        TopTab("Settings");
        Ok("help: and back to the settings", Paint.Letters().Contains("Appearance") && !Paint.Letters().Contains("Goodtoknow"));
        plugin.Settings.IsOpen = false;
        plugin.ActionEditor.Open();
        Frames(4);
        Shot("bar2a-door");
        config.Layouts.Add(new SavedLayout { Name = "Raid night" });
        plugin.ActionEditor.NewButton();
        Frames(4);
        Choose("Murmur");
        Shot("bar2e-ours");
        Choose("Raidnight");
        Ok("bar: a saved layout as well", config.Bar is [{ Line: "/murmur layout Raid night" }], config.Bar[^1].Line);
        Ok("bar: called by its name", plugin.Buttons.Title(config.Bar[0]) == "Raid night");
        plugin.ActionEditor.IsOpen = false;
        Frames(3);
        var raid = ToolAt("Raidnight");
        Is("and it is switched to", sentBy(() => ClickOn(raid.X, raid.Y)), "/murmur layout Raid night");
        config.Layouts.Clear();
        config.Bar.Clear();
        Frames(3);

        // The way someone would do it.
        plugin.ActionEditor.Open(config.Commands[0]);
        Frames(4);
        Shot("bar2-action");
        Choose("Putonthebar");
        Ok("bar: an action goes on it from its own page", config.Bar is [{ Line: "/hug2" }], config.Bar.FirstOrDefault()?.Line);
        Shot("bar2b-button");
        plugin.ActionEditor.IsOpen = false;
        Frames(3);
        var hug = ToolAt("/hug2");
        Ok("bar: and is there", hug != default);
        Is("a click runs it", sentBy(() => ClickOn(hug.X, hug.Y)), "/sunbun hug");

        ClickOn(hug.X, hug.Y, 1);
        Frames(3);
        Shot("bar2c-bar-menu");
        Choose("Newbutton");
        Choose("Emote");
        Type("wave");
        Frames(3);
        Choose("Wave");
        Ok("bar: an emote as well", config.Bar is [_, { Line: "/wave" }], config.Bar[^1].Line);
        Choose("Command");
        Type("sunbun");
        Frames(3);
        Shot("bar2d-button-command");
        Choose("/sunbun");
        Ok("bar: or a plugin's command", config.Bar[^1].Line == "/sunbun", config.Bar[^1].Line);
        plugin.ActionEditor.IsOpen = false;
        Frames(3);
        var sunbun = ToolAt("/sunbun");
        Is("which is sent as if typed", sentBy(() => ClickOn(sunbun.X, sunbun.Y)), "/sunbun");
        config.Bar.RemoveAt(1);

        // Folders, one in another.
        var social = BarButtons.Add(config.Bar, new BarButton { Folder = true, Name = "Social" });
        var greet = BarButtons.Add(config.Bar, new BarButton { Folder = true, Name = "Greetings" }, social);
        BarButtons.Put(config.Bar, config.Bar[0], social);
        BarButtons.Add(config.Bar, new BarButton { Line = "/wave" }, greet);
        BarButtons.Add(config.Bar, new BarButton { Line = "good evening", Name = "Evening" }, greet);
        Frames(3);
        Ok("bar: a button in a folder isn't on the bar", config.Bar is [{ Name: "Social" }] && ToolAt("/hug2") == default);
        BarButtons.Put(config.Bar, social, greet);
        Ok("bar: a folder doesn't go into itself", config.Bar.Contains(social) && !greet.Items.Contains(social));
        var folder = ToolAt("Social");
        ClickOn(folder.X, folder.Y);
        Frames(5);
        Choose("Greetings");
        Frames(20);
        Shot("bar3-folder");
        Ok(
            "bar: a folder opens, with the one inside",
            Paint.Letters() is var all && all.Contains("/hug2") && all.Contains("Evening"),
            Paint.Letters()
        );
        Is("text goes to the channel", sentBy(() => Choose("Evening")), "/say good evening");

        var logs = ToolAt("Chatlogs");
        ClickOn(logs.X, logs.Y, 1);
        Frames(3);
        Choose("Folder");
        Frames(20);
        Shot("bar3b-move");
        Choose("Social");
        Ok("bar: Murmur's own go into folders too", BarButtons.HasTool(config.Bar, "logs") is { } moved && social.Items.Contains(moved));
        ClickOn(W - 3, 3);
        Ok("bar: and leave the bar", ToolAt("Chatlogs") == default);
        folder = ToolAt("Social");
        ClickOn(folder.X, folder.Y);
        Frames(5);
        Shot("bar3c-folder-own");
        Choose("Chatlogs");
        Ok("bar: and still work from there", plugin.Logs.IsOpen);
        plugin.Logs.IsOpen = false;
        plugin.ActionEditor.Open(social);
        Frames(4);
        Shot("bar3d-folder-edit");
        var edit = plugin.ActionEditor.Room.At;
        ClickOn(edit.X + 250, edit.Y + 34);
        Frames(4);
        Shot("bar3f-look");
        Choose("Letters");
        Type("SOC");
        Frames(3);
        Shot("bar3g-letters");
        Ok(
            "bar: a folder can have letters, two at most",
            social is { Letters: "SO", Icon: 0 } && plugin.Buttons.Picture(social) is not null,
            social.Letters
        );
        Choose("Emote");
        Frames(3);
        Shot("bar3h-emotes");
        Choose("Alert");
        Ok("bar: or an emote's picture", social is { Letters: "", Face: "/alert" }, social.Face);
        ClickOn(W - 3, 3);
        ClickOn(W - 3, 3);
        Frames(3);
        Shot("bar3i-pictured");
        social.Face = @"C:\nowhere\gone.png";
        Frames(3);
        Ok("bar: a picture that is gone does no harm", ToolAt("Social") != default);
        social.Face = "";
        plugin.ActionEditor.Open(social);
        Frames(4);
        plugin.ActionEditor.Open(greet.Items[1]);
        Frames(4);
        Shot("bar3e-button-edit");

        var evening = greet.Items[1];
        void Carry(Vector2 from, Vector2 to, string? shot = null)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 6; i++)
            {
                var at = Vector2.Lerp(from, to, i / 6f);
                io.AddMousePosEvent(at.X, at.Y);
                Frames(1);
            }

            Frames(2);
            if (shot is not null)
                Shot(shot);
            io.AddMouseButtonEvent(0, false);
            Frames(3);
        }
        Vector2 Row(int i) => plugin.ActionEditor.Room.At + new Vector2(142, 67 + (42 * i));
        Carry(Row(3), Row(0), "bar3j-carry");
        Ok("bar: dragged onto a folder, it goes in", social.Items.Contains(evening) && !greet.Items.Contains(evening));
        Carry(Row(5), Row(2) - new Vector2(0, 13), "bar3j-carry-between");
        Ok("bar: dragged between others, it goes there", greet.Items is [var first, _] && first == evening, greet.Items.Count);
        Carry(Row(2), Row(0) + new Vector2(0, 256));
        Ok("bar: dragged below all, it is on the bar", config.Bar[^1] == evening);
        Carry(Row(0), Row(1));
        Ok("bar: a folder doesn't go into its own", config.Bar.Contains(social) && social.Items.Contains(greet));
        plugin.ActionEditor.Open();
        Frames(4);
        var order = config.Commands.Where(o => !o.Macro).ToList();
        Carry(Row(0), Row(1) + new Vector2(0, 12), "bar3j-actions");
        Ok(
            "actions: dragged into another order",
            order.Count > 1 && config.Commands.Where(o => !o.Macro).Take(2).SequenceEqual([order[1], order[0]]),
            string.Join("|", config.Commands.Select(o => o.Name))
        );
        BarButtons.Place(config.Bar, evening, greet, 1);

        // Out of a folder: to where the buttons below the list are, or the lower edge of the last one in it.
        Vector2 Out() => plugin.ActionEditor.Room is var all ? all.At + new Vector2(100, all.Size.Y - 40) : default;
        plugin.ActionEditor.OpenButtons();
        Frames(4);
        var row = LineOf("Evening");
        Carry(row + new Vector2(10, 8), Out(), "bar3j-way-out");
        Ok(
            "bar: dragged out of its folder, it goes after that",
            social.Items.IndexOf(evening) == social.Items.IndexOf(greet) + 1 && !greet.Items.Contains(evening),
            string.Join("|", BarButtons.All(config.Bar).Select(b => b.Name + b.Line))
        );
        BarButtons.Place(config.Bar, evening, null, config.Bar.Count);
        BarButtons.Put(config.Bar, evening, social);
        Frames(3);
        var child = greet.Items[0];
        Carry(Row(2), Row(5) + new Vector2(0, 15), "bar3j-lower-edge");
        Ok(
            "bar: the lower edge of the last one is next to the folder",
            config.Bar.IndexOf(child) == config.Bar.IndexOf(social) + 1,
            string.Join("|", BarButtons.All(config.Bar).Select(b => b.Name + b.Line))
        );
        BarButtons.Place(config.Bar, child, greet, 0);
        BarButtons.Place(config.Bar, evening, greet, 1);

        // A name for menus, and a word about it.
        var named = config.Commands.First(o => !o.Macro && o.Name.Length > 0);
        plugin.ActionEditor.Open(named);
        Frames(4);
        Choose("Nameinmenus");
        Type("Cosy look");
        Frames(2);
        Choose("Description");
        Type("For evenings at home");
        Frames(3);
        Shot("bar3k-named");
        Ok("actions: a name for menus and a description", named is { Label: "Cosy look", About: "For evenings at home" }, named.Label);
        Ok(
            "actions: the list shows both",
            Paint.Letters() is var said && said.Contains("Cosylook") && said.Contains("Foreveningsathome"),
            said
        );
        Ok("actions: buttons have that name", plugin.Buttons.Title(new BarButton { Line = "/" + named.Name }) == "Cosy look");
        Ok(
            "actions: and it is there while typing",
            w.Input.Offer("/" + named.Name).Items.Any(i => i.Label == "/" + named.Name && i.Detail == "For evenings at home")
        );
        Ok(
            "actions: shared along with it",
            Shared.Read(new Shared { Actions = [named] }.Write())
                is { Actions: [{ Label: "Cosy look", About: "For evenings at home", Folder: "" }] }
        );
        (named.Label, named.About) = ("", "");

        // Folders for the actions themselves.
        plugin.ActionEditor.Open();
        Frames(4);
        Choose("Newfolder");
        Type("Looks");
        Frames(3);
        Shot("bar3k-new-folder");
        var looks = config.ActionFolders.FirstOrDefault();
        Ok("action folders: a new one", looks is { Name: "Looks", Macro: false }, config.ActionFolders.Count);
        var mine0 = config.Commands.First(o => !o.Macro && o.Folder.Length == 0);
        Carry(Row(1), Row(0), "bar3k-into");
        Ok("action folders: dragged in", mine0.Folder == looks?.Id, mine0.Folder);
        Shot("bar3k-in-it");
        Carry(Row(1), Out(), "bar3k-out");
        Ok("action folders: and out again", mine0.Folder.Length == 0 && config.Commands[^1] == mine0, mine0.Folder);
        var box = LineOf("Whatsinit");
        ClickOn(Row(0).X, Row(0).Y);
        Frames(3);
        var tick = (Paint.Find("What'sinit") ?? box) + new Vector2(8, 30);
        ClickOn(tick.X, tick.Y);
        Ok("action folders: or ticked", config.Commands.Count(o => o.Folder == looks!.Id) == 1, Paint.Letters());
        Shot("bar3k-ticked");
        ClickOn(Row(1).X, Row(1).Y, 1);
        Frames(3);
        Shot("bar3k-menu");
        Choose("None");
        Ok("action folders: moved from the menu", config.Commands.All(o => o.Folder.Length == 0));
        ClickOn(W - 3, 3);
        ActionFolders.Put(config.Commands, mine0, looks);
        plugin.ActionEditor.Open();
        Frames(3);
        ClickOn(Row(0).X, Row(0).Y);
        Choose("Delete");
        Choose("Delete,andkeep");
        Ok(
            "action folders: gone, and what was in it is not",
            config.ActionFolders.Count == 0 && config.Commands.Contains(mine0) && mine0.Folder.Length == 0
        );

        // What can go after a command, behind an arrow next to it.
        plugin.ActionEditor.IsOpen = false;
        var shortcuts = BarButtons.Add(config.Bar, new BarButton { Line = "/murmur", Arguments = true });
        PluginHelp.Forget();
        Frames(4);
        var own = ToolAt("/murmur");
        Is("one with more after it still runs as it is", sentBy(() => ClickOn(own.X, own.Y)), "/murmur");
        ClickOn(own.X + 17, own.Y);
        Frames(4);
        Shot("bar3m-arguments");
        Is("and its arrow has the rest", sentBy(() => Choose("logs")), "/murmur logs");
        Ok("bar: only those with more have an arrow", !plugin.Buttons.HasMore(evening) && plugin.Buttons.HasMore(shortcuts));
        BarButtons.Put(config.Bar, shortcuts, social);
        for (var i = 0; i < 30; i++)
            BarButtons.Add(config.Bar, new BarButton { Line = "/sit", Name = "Row " + i }, social);
        Frames(4);
        folder = ToolAt("Social");
        ClickOn(folder.X, folder.Y);
        Frames(5);
        Shot("bar3n-big-folder");
        Ok("bar: a big folder scrolls", !Paint.Letters().Contains("Row29") && Paint.Letters().Contains("Row1"));
        var there = LineOf("/murmur");
        ImGui.GetIO().AddMousePosEvent(there.X + 6, there.Y + 7);
        Frames(30);
        Shot("bar3o-nested-arguments");
        Ok("bar: in a folder, pointing at it opens the rest", Paint.Letters().Contains("Yoursavedchat"));
        Is("and a click runs it as it is", sentBy(() => ClickOn(there.X + 6, there.Y + 7)), "/murmur");
        Frames(4);
        Ok("bar: which closes the menu", !Paint.Letters().Contains("Yoursavedchat") && !Paint.Letters().Contains("Row1"));
        social.Items.RemoveAll(b => b.Line == "/sit" || b == shortcuts);
        Frames(3);

        // One that does something and holds others.
        social.Line = "/wave";
        Frames(4);
        folder = ToolAt("Social");
        Is("a folder can do something itself", sentBy(() => ClickOn(folder.X, folder.Y)), "/wave");
        ClickOn(folder.X + 17, folder.Y);
        Frames(4);
        Shot("bar3p-both");
        Ok("bar: with the rest behind its arrow", Paint.Letters().Contains("Greetings"));
        ClickOn(W - 3, 3);
        plugin.ActionEditor.Open(social);
        Frames(4);
        Shot("bar3q-both-edit");
        social.Line = "";

        // Commands that aren't there.
        var gone = BarButtons.Add(config.Bar, new BarButton { Line = "/nosuchthing on", Name = "Lost" });
        Ok(
            "bar: a missing command is known",
            plugin.Commands.Missing(gone.Line)
                && !new[] { "/wave", "/s hi", "/sunbun hug", "/ac Sprint", "/murmur logs", "hello", "/wait 3" }.Any(plugin.Commands.Missing)
        );
        plugin.ActionEditor.Open(gone);
        Frames(4);
        Shot("bar3r-missing");
        plugin.ActionEditor.IsOpen = false;
        Frames(2);
        Ok("bar: and its button says so", ToolAt("/nosuchthingisn'tthere") != default);
        BarButtons.Remove(config.Bar, gone);
        plugin.ActionEditor.OpenButtons();
        Frames(3);

        // Names of abilities, with their icons.
        Abilities.Look();
        for (var i = 0; i < 200 && Abilities.Looking; i++)
            Thread.Sleep(20);
        Ok(
            "abilities: icons by name",
            Abilities.IconOf("/ac \"Great Strides\" <wait.2>") > 0
                && Abilities.IconOf("/ac Sprint <me>") > 0
                && Abilities.IconOf("/ac \"byregot's blessing\"") > 0
                && Abilities.IconOf("/ac \"No Such Thing\"") == 0
                && Abilities.IconOf("/wave") == 0
        );
        var touches = w.Input.Offer("/ac \"basic t").Items;
        Ok(
            "abilities: names are suggested",
            touches is [{ Label: "Basic Touch", Icon: > 0, Insert: "\"Basic Touch\" " }, ..],
            string.Join("|", touches.Select(s => s.Label))
        );
        Ok("abilities: all of them right after the command", w.Input.Offer("/ac ").Items.Count > 20);
        Ok("abilities: not after the name", w.Input.Offer("/ac \"Basic Touch\" ").Items.Count == 0);
        plugin.ActionEditor.NewButton();
        Frames(4);
        Choose("Amessageora/command");
        Type("/ac gr");
        Frames(4);
        Shot("bar3s-abilities");
        Type("eat str");
        Frames(2);
        Press(ImGuiKey.Tab);
        Frames(4);
        var strides = BarButtons.All(config.Bar).First(b => b.Line.StartsWith("/ac"));
        Ok("abilities: Tab takes one", strides.Line.Trim() == "/ac \"Great Strides\"", strides.Line);
        var (corner, _) = plugin.ActionEditor.Room;
        var tipped = false;
        for (var y = 60; y < 200 && !tipped; y += 6)
        {
            ImGui.GetIO().AddMousePosEvent(corner.X + 212 + 34, corner.Y + y);
            Frames(2);
            tipped = Paint.Letters().Contains("Crafters");
        }

        Shot("bar3t-ability");
        Ok("abilities: the icon tells whose it is", tipped, Abilities.About(strides.Line));
        BarButtons.Remove(config.Bar, strides);

        // Picked by their icons.
        var job = Abilities.Job;
        Abilities.Job = () => 8;
        var rotation = new CustomCommand { Macro = true, Name = "Rotation" };
        config.Commands.Add(rotation);
        plugin.ActionEditor.Open(rotation);
        Frames(4);
        Choose("Ability");
        Shot("bar3u-ability-picker");
        var mine = Abilities.For(8, "", false);
        Ok(
            "abilities: those of the job",
            mine.Any(a => a.Name == "Basic Touch") && mine.Any(a => a.Name == "Great Strides") && mine.All(a => a.Name != "Gravity"),
            string.Join("|", mine.Select(a => a.Name))
        );
        Ok(
            "abilities: the general ones after them",
            mine.SkipWhile(a => !a.General).ToList() is { Count: > 30 } general
                && general.All(a => a.General && a.Line.StartsWith("/gaction ") && Abilities.IconOf(a.Line) > 0)
                && new[] { "Sprint", "Repair", "Mount Roulette", "Jump" }.All(n => general.Exists(a => a.Name == n)),
            string.Join("|", mine.Select(a => a.Line))
        );
        Ok("abilities: role ones too", Abilities.For(19, "", false).Any(a => a.Name == "Rampart"));
        Ok("abilities: none that are gone", Abilities.For(19, "spineshatter", false).Count == 0);
        Ok("abilities: a job has those of its class too", Abilities.For(19, "", false).Any(a => a.Name == "Fast Blade"));
        Ok("abilities: and PvP apart", Abilities.For(19, "", true) is [{ Line: ['/', 'p', 'v', 'p', ..] }, ..]);
        var search = LineOf("Search");
        for (var i = 0; i < 2; i++)
            ClickOn(search.X + 10 + (40 * i), search.Y + 45);
        Frames(3);
        Shot("bar3v-abilities-added");
        Ok(
            "abilities: a click on each adds them in order",
            rotation.Lines().SequenceEqual(mine.Take(2).Select(a => a.Line)),
            string.Join("|", rotation.Lines())
        );
        Ok("abilities: and the list stays open", Paint.Letters().Contains("Search") || Paint.Letters().Contains("PvP"));
        ClickOn(W - 3, 3);
        Abilities.Job = job;
        config.Commands.Remove(rotation);
        plugin.ActionEditor.OpenButtons();
        Frames(3);
        TestSharing(social);

        // Suggestions where the line is typed.
        plugin.ActionEditor.NewButton();
        Frames(4);
        Choose("Amessageora/command");
        Type("/sunbu");
        Frames(3);
        Shot("bar3k-suggest");
        var made = BarButtons.All(config.Bar).First(b => b.Line == "/sunbu");
        Press(ImGuiKey.Tab);
        Frames(4);
        Ok("bar: a command is suggested, and Tab takes it", made.Line.Trim() == "/sunbun", made.Line);
        Type("hug");
        Ok("bar: and typing goes on after it", made.Line == "/sunbun hug", made.Line);
        for (var i = 0; i < 11; i++)
            Press(ImGuiKey.Backspace);
        Type("/wav");
        Frames(3);
        Press(ImGuiKey.DownArrow);
        Press(ImGuiKey.Enter);
        Frames(4);
        Ok("bar: an arrow and Enter too", made.Line.Trim() == "/wave", made.Line);
        for (var i = 0; i < 8; i++)
            Press(ImGuiKey.Backspace);
        Type("/murmur la");
        Frames(3);
        for (var i = 0; i < 2; i++)
            Press(ImGuiKey.Backspace);
        Frames(3);
        Shot("bar3l-suggest-options");
        var pick = LineOf("logs");
        ClickOn(pick.X + 6, pick.Y + 7);
        Frames(4);
        Ok("bar: or a click", made.Line.Trim() == "/murmur logs", made.Line);
        BarButtons.Remove(config.Bar, made);
        plugin.ActionEditor.Open(greet.Items[1]);
        Frames(4);
        BarButtons.Shift(config.Bar, greet.Items[1], -1);
        Ok("bar: the order in a folder can be changed", greet.Items[0].Name == "Evening");
        BarButtons.Renamed(config.Bar, "hug2", "cuddle");
        Ok("bar: a renamed action keeps its button", BarButtons.All(config.Bar).Any(b => b.Line == "/cuddle"));
        plugin.ActionEditor.IsOpen = false;
        Frames(3);

        ImGui.SetWindowSize("Murmur###MurmurMain", new Vector2(10, 10));
        for (var i = 0; i < 12; i++)
            BarButtons.Add(config.Bar, new BarButton { Line = "/sit" });
        Frames(4);
        Ok("bar: a narrow chat keeps the search and hide buttons", ToolAt("Searchmessages") != default && ToolAt("Hidethechat") != default);
        Shot("bar3f-narrow");
        ImGui.SetWindowSize("Murmur###MurmurMain", new Vector2(400, 285));
        config.Bar.Clear();
        Frames(4);
        Ok("bar: without the folder its buttons are back", ToolAt("Chatlogs") != default);
    }

    private void TestSharing(BarButton folder)
    {
        var (config, copy, paste) = (plugin.Config, Murmur.UI.Draw.Copy, Murmur.UI.Draw.Paste);
        var (bar, commands) = (config.Bar.ToList(), config.Commands.ToList());
        var held = "";
        Murmur.UI.Draw.Copy = s => held = s;
        Murmur.UI.Draw.Paste = () => held;
        try
        {
            var hers = new CustomCommand { Name = "evening", Text = "good evening\n/wait 2\n/unheardof bow" };
            config.Commands.Add(hers);
            var given = new BarButton
            {
                Folder = true,
                Name = "Tea house",
                Face = @"C:\Users\someone\a.png",
            };
            given.Items.AddRange([
                new BarButton { Line = "/evening" },
                new BarButton { Line = "/unheardof", Name = "Bow" },
                new BarButton { Tool = "logs" },
            ]);
            config.Bar.Add(given);
            plugin.ActionEditor.Open(given);
            Frames(4);
            Shot("bar5-share");
            ClickIcon("Copytoshare");
            Shot("bar5a-shared");
            Ok("sharing: copied as text", held.StartsWith("MURMUR1:"), held);
            var read = Shared.Read("look at this " + held + " \n");
            Ok(
                "sharing: a folder goes with the actions in it, without own buttons and paths",
                read is { Buttons: [{ Name: "Tea house", Face: "", Items.Count: 2 }], Actions: [{ Name: "evening" }] },
                JsonConvert.SerializeObject(read)
            );
            ClickOn(W - 3, 3);
            hers.Text = "something else";
            var (had, hadOnes) = (config.Bar.Count, config.Commands.Count);
            ClickIcon("Addacopiedone");
            Frames(3);
            Shot("bar5b-import");
            Ok(
                "sharing: shows what comes in",
                Paint.Letters() is var said && said.Contains("Teahouse") && said.Contains("/unheardofbow"),
                said
            );
            Ok("sharing: nothing is added before that is asked", config.Bar.Count == had && config.Commands.Count == hadOnes);
            Choose("Add");
            var got = config.Bar[^1];
            Ok(
                "sharing: added next to one of the same name",
                config.Bar.Count == had + 1
                    && got.Items.Count == 2
                    && got.Items[0].Line == "/evening2"
                    && config.Commands[^1].Name == "evening2",
                JsonConvert.SerializeObject(got)
            );
            held = "nothing to see";
            ClickIcon("Addacopiedone");
            Shot("bar5c-nothing");
            Ok("sharing: other text adds nothing", Paint.Letters().Contains("Copywhatsomeoneshared"));
            ClickOn(W - 3, 3);
            foreach (var bad in new[] { "MURMUR1:", "MURMUR1:abc", "MURMUR1:AAAA", "MURMUR1:" + new string('A', 600_000) })
                Ok("sharing: broken text is no harm " + bad.Length, Shared.Read(bad) is null);
        }
        finally
        {
            (Murmur.UI.Draw.Copy, Murmur.UI.Draw.Paste) = (copy, paste);
            config.Bar.Clear();
            config.Bar.AddRange(bar);
            config.Commands.Clear();
            config.Commands.AddRange(commands);
            plugin.ActionEditor.Open(folder);
            Frames(3);
        }
    }

    // A button without words, found by its tip.
    private void ClickIcon(string tip)
    {
        var (at, size) = plugin.ActionEditor.Room;
        foreach (var y in new[] { 20f, size.Y - 24 })
            for (var x = 8f; x < size.X; x += 9)
            {
                ImGui.GetIO().AddMousePosEvent(at.X + x, at.Y + y);
                Frames(2);
                if (!Paint.Letters().Contains(tip))
                    continue;
                ClickOn(at.X + x, at.Y + y);
                Frames(5);
                return;
            }

        Ok("found the button " + tip, false);
    }

    private void TestMacroBuilder()
    {
        var config = plugin.Config;
        var (had, read, write, open, copy) = (
            plugin.Macros.All,
            plugin.Macros.Read,
            plugin.Macros.Write,
            plugin.Macros.Open,
            Murmur.UI.Draw.Copy
        );
        (bool Shared, int At, string Name, List<string> Lines)? saved = null;
        var copied = "";
        plugin.Macros.All = shared => shared ? [] : [new MacroInfo("Food", 66001, false, 3)];
        plugin.Macros.Read = (_, _) => [.. new[] { "/ac Sprint <me>", "yum", "" }.Select(Encoding.UTF8.GetBytes)];
        plugin.Macros.Write = (shared, at, name, lines) =>
            saved = (shared, at, Encoding.UTF8.GetString(name), lines.ConvertAll(Encoding.UTF8.GetString));
        plugin.Macros.Open = () => false;
        Murmur.UI.Draw.Copy = s => copied = s;

        plugin.ActionEditor.New(true);
        Frames(5);
        Type("Raid Call");
        Press(ImGuiKey.Tab);
        Type("stack middle");
        Press(ImGuiKey.Enter);
        Type("/wait 3");
        Frames(3);
        var macro = config.Commands[^1];
        Ok("macros: a name with spaces and capitals", macro is { Macro: true, Name: "Raid Call" }, macro.Name);
        Shot("bar4-macro");
        Choose("Copy");
        Ok("macros: copied as text", copied == "stack middle\n/wait 3", copied);
        Choose("Savetogame");
        Shot("bar4b-slots");
        // The first row is one above the second.
        Vector2 Slot(int i)
        {
            var (at, below) = (LineOf("1" + i), LineOf("2" + i));
            return new Vector2(at.X + 6, at.Y + 7 - (below.Y - at.Y));
        }
        ClickOn(Slot(3).X, Slot(3).Y);
        Frames(3);
        Shot("bar4c-replace");
        Ok("macros: asks before replacing one", saved is null && Paint.Letters().Contains("Clickagaintoreplace\"Food\""), Paint.Letters());
        ClickOn(Slot(5).X, Slot(5).Y);
        Frames(3);
        Ok(
            "macros: an empty place takes it, text without a channel",
            saved is { Shared: false, At: 5, Name: "Raid Call", Lines: ["stack middle", "/wait 3"] },
            saved
        );
        Shot("bar4d-saved");
        plugin.Macros.Open = () => true;
        Ok("macros: not under the game's open window", plugin.Macros.Save(macro, false, 5)?.StartsWith("Close the game's") == true);
        plugin.Macros.Open = () => false;
        Choose("Fromthegame");
        ClickOn(Slot(3).X, Slot(3).Y);
        Frames(3);
        Ok(
            "macros: one of the game's can be changed here",
            config.Commands[^1] is { Macro: true, Name: "Food", Text: "/ac Sprint <me>\nyum" },
            config.Commands[^1].Text
        );
        var food = config.Commands[^1];
        Shot("bar4e-from-game");
        food.Text += "\n/sit";
        saved = null;
        Choose("Savetoindividual3");
        Ok("macros: and goes straight back where it was", saved is { At: 3, Lines: ["/ac Sprint <me>", "yum", "/sit"] }, saved);
        saved = null;
        Choose("Savetoindividual3");
        Ok("macros: but not over a change made in the game", saved is null && Paint.Letters().Contains("Replaceit?"), saved);
        Choose("Replaceit?");
        Ok("macros: unless told twice", saved is { At: 3 }, saved);
        food.Owner = "Someone Else";
        Ok("macros: nor into another character's", !plugin.Macros.HasPlace(food));
        food.Shared = true;
        Ok("macros: shared ones are for all of them", plugin.Macros.HasPlace(food));
        Ok("macros: they aren't commands", plugin.Commands.Actions.All(c => !c.Macro));
        var phrase = plugin.Phrases.All.First(p => !p.IsCommand);
        plugin.Macros.Read = (_, _) => [Murmur.Text.AutoTranslate.Encode(phrase)];
        Ok("macros: with auto-translate", plugin.Macros.Load(new MacroInfo("x", 0, false, 1)).Text == phrase.Token);
        (plugin.Macros.All, plugin.Macros.Read, plugin.Macros.Write, plugin.Macros.Open, Murmur.UI.Draw.Copy) = (
            had,
            read,
            write,
            open,
            copy
        );
        plugin.ActionEditor.IsOpen = false;
        Frames(3);
    }

    private void TestSteps()
    {
        var (config, paste) = (plugin.Config, Murmur.UI.Draw.Paste);
        config.Commands.Clear();
        plugin.ActionEditor.New();
        Frames(5);
        Shot("bar5-empty");
        Type("evening");
        Press(ImGuiKey.Tab);
        Type("hello there");
        Press(ImGuiKey.Enter);
        Frames(3);
        Type("/wave");
        Frames(3);
        var one = config.Commands[^1];
        Ok("steps: Enter goes to a new one", one.Text == "hello there\n/wave", one.Text);
        Press(ImGuiKey.Enter);
        Frames(3);
        Press(ImGuiKey.Backspace);
        Frames(4);
        Ok("steps: Backspace takes an empty one away", one.Text == "hello there\n/wave", one.Text);
        Type(" <t>");
        Frames(3);
        Ok("steps: and goes on in the one above", one.Text == "hello there\n/wave <t>", one.Text);
        Choose("Wait");
        Choose("2seconds");
        Ok("steps: a wait comes after the one being changed", one.Text == "hello there\n/wave <t>\n/wait 2", one.Text);
        Choose("Message");
        Choose("Party");
        Type("ready?");
        Frames(3);
        Ok("steps: a message is ready to type", one.Text.EndsWith("/wait 2\n/party ready?"), one.Text);
        Shot("bar5b-steps");
        Press(ImGuiKey.Enter);
        Frames(3);
        Murmur.UI.Draw.Paste = () => "/sit\r\n/yell all of it\r\n";
        var io = ImGui.GetIO();
        io.AddKeyEvent(ImGuiKey.ModCtrl, true);
        Press(ImGuiKey.V);
        io.AddKeyEvent(ImGuiKey.ModCtrl, false);
        Frames(4);
        Ok("steps: several lines are pasted as several steps", one.Lines() is [_, _, _, _, "/sit", "/yell all of it"], one.Text);

        var (from, to) = (LineOf("hellothere"), LineOf("/wait2"));
        io.AddMousePosEvent(from.X - 36, from.Y + 7);
        Frames(2);
        io.AddMouseButtonEvent(0, true);
        Frames(2);
        for (var i = 1; i <= 10; i++)
        {
            io.AddMousePosEvent(from.X - 36, from.Y + 7 + ((to.Y - from.Y) * i / 10));
            Frames(1);
        }
        Frames(2);
        Shot("bar5c-dragging");
        io.AddMouseButtonEvent(0, false);
        Frames(3);
        Ok("steps: dragged into another order", one.Lines() is ["/wave <t>", "/wait 2", "hello there", ..], one.Text);
        var sit = LineOf("/sit");
        io.AddMousePosEvent(sit.X + 40, sit.Y + 7);
        Frames(2);
        Shot("bar5d-hover");
        Choose("evening");
        var room = plugin.ActionEditor.Room;
        var switchAt = room.At + new Vector2(room.Size.X - 11, 21);
        ClickOn(switchAt.X, switchAt.Y);
        Frames(3);
        Ok("steps: can be written as one text instead, and stays so", config.ActionsAsText);
        Ok("steps: nothing extra goes in the settings", !Newtonsoft.Json.JsonConvert.SerializeObject(config.Commands).Contains("Shortcut"));
        Shot("bar5e-text");
        plugin.Config.ActionsAsText = false;
        Murmur.UI.Draw.Paste = paste;
        plugin.ActionEditor.IsOpen = false;
        Frames(3);
    }
}
