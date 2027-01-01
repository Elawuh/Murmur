using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    // Dalamud goes on outlining everything after a text whose outline was never closed, also one of another plugin.
    private void TestForeignOutline()
    {
        plugin.Store.Clear();
        plugin.Window.Open(Convs.Home);
        Say(Dalamud.Game.Text.XivChatType.Say, plugin.PlayerName, "have a good nap");
        ImGui.GetIO().AddMousePosEvent(W - 3, 3);
        int Letters() => Paint.Letters().Split("haveagoodnap").Length - 1;
        int Corners()
        {
            plugin.Restyle();
            Frames(3);
            return ImGui.GetDrawData().TotalVtxCount;
        }
        var before = Corners();
        var bytes = new Lumina.Text.SeStringBuilder().PushEdgeColorRgba(0xFF2020FF).Append("open").ToArray();
        void Theirs() =>
            Dalamud.Interface.Utility.ImGuiHelpers.SeStringWrapped(
                bytes,
                new Dalamud.Interface.ImGuiSeStringRenderer.SeStringDrawParams
                {
                    TargetDrawList = ImGui.GetBackgroundDrawList(),
                    ScreenOffset = new Vector2(700, 20),
                    Font = ImGui.GetFont(),
                    FontSize = 16,
                }
            );
        alsoDraw += Theirs;
        Frames(2);
        var with = Corners();
        alsoDraw -= Theirs;
        Shot("107-foreign-outline");
        // Theirs is four letters, nine times over with its outline.
        Ok(
            "outline: one of another plugin doesn't spread to messages",
            with - before <= 4 * 4 * 9 && Letters() == 1,
            (before, with, Letters())
        );
        plugin.Store.Clear();
        plugin.Restyle();
        Frames(3);
    }

    // Everything else that opens the game's chat: linkshell windows, keys Murmur doesn't know, controllers.
    private void TestOpenings(Func<string, bool> game, Action<Murmur.Game.OpenCatcher.Channel?> be)
    {
        var (w, c) = (plugin.Window, plugin.Config);
        var o = plugin.Openings;

        string Then(string text, Murmur.Game.OpenCatcher.Channel? now)
        {
            w.Input.SetTarget(new Target(Chan.Party));
            ClickOn(W - 3, 3);
            Frames(4);
            be(now);
            if (!game(text))
                return "game";
            o.Open();
            Frames(4);
            var t = w.Input.Target;
            return (w.Input.Active ? "" : "not typing ") + t.Chan + (t.Index > 0 ? t.Index : "") + t.Name + w.Input.Text;
        }

        void Is(string what, string want, string got) => Ok($"opening: {what}", want == got, got);

        (c.TakeKeys, c.HideNative) = (true, false);
        w.Open(Convs.Home);
        o.Remember(1, 0);
        Is("a linkshell window", "Linkshell3", Then("", new(21, 0)));
        Is("a cross-world one", "CrossLinkshell8", Then("", new(16, 0)));
        o.Remember(21, 0);
        Is("the linkshell the game was already in", "Linkshell3", Then("", new(21, 0)));
        Is("a controller stays in Murmur's channel", "Party", Then("", new(21, 0, Plain: true)));
        o.Remember(1, 0);
        Is("the game's old channel changes nothing", "Party", Then("", new(1, 0)));
        Is("a key for one message", "Say", Then("", new(1, 0, Picked: true)));
        Is("a key to stay in a channel", "Alliance", Then("", new(3, 0)));
        Is("a key for a command", "Party/", Then("/", new(1, 0, Plain: true)));
        w.Input.SetText("", 0);
        Is("a reply to someone else", "TellSela Marsh", Then("", new(17, 5, "Sela Marsh", plugin.HomeWorld)));
        Is("an unknown channel only opens the box", "Party", Then("", new(40, 0)));
        Is("nothing to read", "game", Then("", null));

        (c.TakeKeys, c.HideNative) = (false, true);
        w.Open(Convs.Home);
        Is("just chat is the game's without the keys", "game", Then("", new(1, 0, Plain: true)));
        Is("but a linkshell window opens here", "Linkshell1", Then("", new(19, 0)));
        c.HideNative = false;
        Is("unless the game's chat is there", "game", Then("", new(19, 0)));

        // Another plugin that starts a tell only tells the game who it is for.
        string Elsewhere(string name, string world, int updates)
        {
            w.Open(Convs.Party);
            w.Input.SetTarget(new Target(Chan.Party));
            ClickOn(W - 3, 3);
            Frames(4);
            o.Told(name, world);
            for (var i = 0; i < updates; i++)
                o.Update();
            Frames(4);
            return (w.Input.Active ? "" : "not typing ") + w.Input.Target.Chan + w.Input.Target.Name;
        }
        (c.TakeKeys, c.HideNative) = (true, false);
        Is("a tell another plugin starts", "TellSela Marsh", Elsewhere("Sela Marsh", plugin.HomeWorld, 3));
        o.Told("Hale Winter", plugin.HomeWorld);
        Is("the game's own menu says more", "Linkshell3", Then("", new(21, 0)));
        o.Update();
        o.Update();
        Is("and it is only taken over once", "Party", Elsewhere("", "", 3).Replace("not typing ", ""));
        (c.TakeKeys, c.HideNative) = (false, true);
        Is("also with only the game's chat hidden", "TellHale Winter", Elsewhere("Hale Winter", plugin.HomeWorld, 3));
        (c.TakeKeys, c.HideNative) = (false, false);
        Is("but not with the game's chat in use", "not typing Party", Elsewhere("Hale Winter", plugin.HomeWorld, 3));
        Is("nor without a name", "not typing Party", Elsewhere("", "", 3));

        List<int> mine = [1, 3, 4];
        int Step(int from, int by) => Murmur.Game.KeyTakeover.Step(mine, from, by);
        Ok(
            "opening: going round the linkshells",
            (Step(0, 1), Step(1, 1), Step(4, 1), Step(0, -1), Step(1, -1), Step(3, -1)) == (1, 3, 1, 4, 4, 1)
                && Murmur.Game.KeyTakeover.Step([], 1, 1) == 0
        );
        w.Input.SetTarget(Target.Say);
        w.Open(Convs.Home);
        ClickOn(W - 3, 3);
        Frames(3);
    }

    // The details of a pair are only there a moment after the menu opens, and make it longer.
    private void TestMenuPlace()
    {
        var (w, c, io) = (plugin.Window, plugin.Config, ImGui.GetIO());
        var colours = c.NameColours;
        float Bottom() => LineOf("Mute").Y;
        plugin.Commands.Near = (_, _) => false;
        io.AddMousePosEvent(500, H - 30);
        Frames(3);
        w.OpenPlayer("Hale Winter", plugin.HomeWorld);
        Frames(5);
        var before = Bottom();
        c.NameColours = true;
        Frames(5);
        Shot("106-menu-bottom");
        Ok("menu: a longer one moves up", Paint.Letters().Contains("Nickname") && Math.Abs(Bottom() - before) < 8, (before, Bottom()));
        c.NameColours = colours;
        ClickOn(W - 3, 3);
        Frames(3);
    }

    private void TestStartingTells()
    {
        const string Hale = "Hale Winter";
        var (w, c, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        var tell = Convs.Tell(Hale, here);
        var (picked, keys, hides) = (plugin.Openings.Current, c.TakeKeys, c.HideNative);
        Murmur.Game.OpenCatcher.Channel? now = null;
        plugin.Openings.Current = () => now;

        // What the game tells its chat window when a tell is started, or when Enter is pressed.
        bool Game(string text, (string, string)? who = null, int about = 5)
        {
            var values = stackalloc AtkValue[49];
            new Span<AtkValue>(values, 49).Clear();
            values[0].SetInt(about);
            var bytes = System.Text.Encoding.UTF8.GetBytes(text + "\0");
            fixed (byte* p = bytes)
            {
                values[2].Type = AtkValueType.String;
                values[2].String = p;
                if (who is { } person)
                    now = new(17, 7, person.Item1, person.Item2, true);
                return plugin.Openings.OnRefresh(values, 49);
            }
        }

        void Wait(double seconds)
        {
            for (var until = DateTime.Now.AddSeconds(seconds); DateTime.Now < until; )
            {
                Frames(1);
            }
        }
        string Ready()
        {
            var main = w.Input.Active && w.Input.Target is { Chan: Chan.Tell, Name: Hale } && !w.Tucked;
            var pop = plugin.Panels.For(tell) is { } p && p.Input.Active;
            return main ? "main"
                : pop ? "popout"
                : $"nowhere: view {w.View}, target {w.Input.Target}, active {w.Input.Active}";
        }
        void Clean()
        {
            c.TellWindow = false;
            if (plugin.IsPopped(tell))
                w.TogglePop(tell);
            plugin.HideNames(false);
            w.Untuck();
            plugin.Store.Clear();
            w.Open(Convs.Home);
            w.Input.SetTarget(Target.Say);
            ClickOn(W - 3, 3);
            Wait(0.6);
        }
        void Each(string how, Action start)
        {
            foreach (
                var (name, set, want) in new (string, Action, string)[]
                {
                    ("plainly", () => { }, "main"),
                    ("while typing", () => w.Focus(Target.Say, ""), "main"),
                    ("with that tell open", () => w.Open(tell), "main"),
                    ("popped out", () => w.TogglePop(tell), "popout"),
                    ("with a tells window", () => c.TellWindow = true, "popout"),
                    ("minimised", () => Press("hide"), "main"),
                    ("with names hidden", () => plugin.HideNames(true), "main"),
                }
            )
            {
                Clean();
                set();
                Frames(6);
                start();
                Wait(0.3);
                Ok($"tell {how}, {name}", Ready() == want, Ready());
            }
            Clean();
        }
        void Press(string id) => typeof(Murmur.UI.ChatWindow).GetMethod("Tuck", Any)!.Invoke(w, []);

        void Ours()
        {
            w.OpenPlayer(Hale, here);
            Frames(4);
            var at = Paint.Find("Sendatell") ?? new Vector2(-1);
            ClickOn(at.X + 4, at.Y + 4);
        }
        Each("from our menu", Ours);
        c.TakeKeys = true;
        foreach (var (how, start) in new (string, Action)[] { ("our", Ours), ("the game's", () => Game("", (Hale, here))) })
        foreach (
            var (name, set) in new (string, Action)[]
            {
                ("plainly", () => { }),
                ("popped out", () => w.TogglePop(tell)),
                ("with a tells window", () => c.TellWindow = true),
                ("minimised", () => Press("hide")),
            }
        )
        {
            Clean();
            c.TellFromHome = true;
            set();
            Frames(6);
            start();
            Wait(0.3);
            Ok($"tell in Home from {how} menu, {name}", Ready() == "main" && w.View == Convs.Home, Ready() + " " + w.View);
            w.Open(Convs.Company);
            start();
            Wait(0.3);
            Ok(
                $"tell in Home from {how} menu, {name}: only if that was open",
                w.View == tell || Ready() == "popout",
                Ready() + " " + w.View
            );
        }

        c.TellFromHome = false;
        var stopped = true;
        Each("from the player menu", () => stopped &= Game("", (Hale, here)));
        Each("from the friends list", () => stopped &= Game($"/tell {Hale}@{here} "));
        Ok("tell: the game's box stays closed", stopped);

        c.TakeKeys = false;
        Ok("tell: left to the game when Murmur doesn't take the keys", !Game("", (Hale, here)));
        c.HideNative = true;
        Ok("tell: unless its chat is hidden", Game("", (Hale, here)));
        Wait(0.1);
        Ok("tell: and then it opens here too", Ready() == "main", Ready());
        Clean();
        (c.TakeKeys, c.HideNative) = (true, false);
        now = null;
        Ok("tell: opening the chat to talk is no tell", !Game("", (Hale, here), 4));
        now = null;
        Ok("tell: nor is a line without a person", !Game("hello") && !Game(""));
        Wait(0.1);
        Ok("tell: so nothing happened", w.View == Convs.Home && w.Input.Target.Chan == Chan.Say, w.View);

        now = null;
        TestOpenings(text => Game(text), c => now = c);
        (plugin.Openings.Current, c.TakeKeys, c.HideNative) = (picked, keys, hides);
        Frames(3);
    }
}
