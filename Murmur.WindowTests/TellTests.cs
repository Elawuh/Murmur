using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    // The details of a pair are only there a moment after the menu opens, and make it longer.
    private void TestMenuPlace()
    {
        var (w, c, io) = (plugin.Window, plugin.Config, ImGui.GetIO());
        var colours = c.NameColours;
        float Bottom() => LineOf("Copyname").Y;
        c.NameColours = false;
        io.AddMousePosEvent(500, H - 30);
        Frames(3);
        w.OpenPlayer("Hale Winter", plugin.HomeWorld);
        Frames(5);
        var before = Bottom();
        c.NameColours = true;
        Frames(5);
        Shot("106-menu-bottom");
        Ok("menu: a longer one moves up", Paint.Letters().Contains("Namecolour") && Math.Abs(Bottom() - before) < 8, (before, Bottom()));
        c.NameColours = colours;
        ClickOn(W - 3, 3);
        Frames(3);
    }

    private void TestStartingTells()
    {
        const string Hale = "Hale Winter";
        var (w, c, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        var tell = Convs.Tell(Hale, here);
        var (picked, keys, hides) = (plugin.Tells.Picked, c.TakeKeys, c.HideNative);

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
                plugin.Tells.Picked = () => who;
                return plugin.Tells.OnRefresh(values, 49);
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

        Each("from our menu", () =>
        {
            w.OpenPlayer(Hale, here);
            Frames(4);
            var at = Paint.Find("Sendatell") ?? new Vector2(-1);
            ClickOn(at.X + 4, at.Y + 4);
        });
        c.TakeKeys = true;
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
        Ok("tell: opening the chat to talk is no tell", !Game("", (Hale, here), 4));
        Ok("tell: nor is a line without a person", !Game("/tell ") && !Game("hello") && !Game(""));
        Wait(0.1);
        Ok("tell: so nothing happened", w.View == Convs.Home && w.Input.Target.Chan == Chan.Say, w.View);

        (plugin.Tells.Picked, c.TakeKeys, c.HideNative) = (picked, keys, hides);
        Frames(3);
    }
}
