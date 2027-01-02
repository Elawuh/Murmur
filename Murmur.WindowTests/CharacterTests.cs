using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.UI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public sealed unsafe partial class WindowTests
{
    private void TestTwoGames()
    {
        // One file on disk, two games that each have their own copy.
        string? disk = null;
        var (time, writes) = (DateTime.Today, 0);
        SettingsFile Game() =>
            new(
                () => disk is null ? null : JsonConvert.DeserializeObject<Configuration>(disk),
                c => (disk, time, writes) = (JsonConvert.SerializeObject(c), time.AddSeconds(1), writes + 1),
                () => disk is null ? null : time,
                _ => { }
            );
        Configuration Disk() => JsonConvert.DeserializeObject<Configuration>(disk!)!;

        var (one, two) = (Game(), Game());
        var a = one.Load();
        a.Theme = "Paper";
        a.OwnWords.Add("moonlit");
        a.PeopleColours["Juno Farrow@Gilgamesh"] = 1;
        one.Save(a);
        var b = two.Load();
        Ok("two games: the second starts with the same", b.Theme == "Paper" && b.OwnWords is ["moonlit"]);
        b.Opacity = 0.5f;
        b.PeopleColours["Hale Winter@Gilgamesh"] = 2;
        two.Save(b);
        a.Clock24 = true;
        a.PeopleColours["Sela Marsh@Gilgamesh"] = 3;
        one.Save(a);
        var d = Disk();
        Ok("two games: neither undoes the other", d is { Opacity: 0.5f, Clock24: true, Theme: "Paper" }, (d.Opacity, d.Clock24, d.Theme));
        Ok("two games: names and colours of both are kept", d.PeopleColours.Count == 3, d.PeopleColours.Count);
        a.PeopleColours.Remove("Sela Marsh@Gilgamesh");
        b.Opacity = 0.9f;
        two.Save(b);
        one.Save(a);
        d = Disk();
        Ok("two games: what one removes is gone", d.PeopleColours.Count == 2 && d.Opacity == 0.9f, (d.PeopleColours.Count, d.Opacity));
        Ok("two games: lists aren't doubled", d.OwnWords is ["moonlit"], d.OwnWords.Count);
        a.Theme = "Plum";
        one.Save(a);
        two.Save(b);
        Ok("two games: a save without changes changes nothing", Disk() is { Theme: "Plum", Opacity: 0.9f });
        Ok("two games: one write for each save", writes == 7, writes);

        var big = new Configuration();
        for (var i = 0; i < 3000; i++)
            big.PeopleColours[$"Person {i}@Gilgamesh"] = (uint)i;
        one.Save(big);
        two.Save(big);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        one.Save(big);
        Ok("two games: quick enough, even with a big file", watch.ElapsedMilliseconds < 200, watch.ElapsedMilliseconds);
    }

    private void Play(string name)
    {
        foreach (var n in new[] { "", name })
        {
            character = n;
            typeof(Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
            Frames(3);
        }
    }

    private void TestShellsPerCharacter()
    {
        var (c, first) = (plugin.Config, character);
        var (read, nameOf) = (plugin.ReadLinkshells, Names.LinkshellName);
        var mine = new Dictionary<string, string>
        {
            ["ls1"] = "Cedar Lantern",
            ["ls2"] = "Quiet Harbour",
            ["cw1"] = "Moonlit Teahouse",
        };
        var alts = new Dictionary<string, string> { ["ls1"] = "Copper Kettle", ["cw2"] = "Moonlit Teahouse" };
        var now = mine;
        plugin.ReadLinkshells = () => [.. now.Keys];
        Names.LinkshellName = conv => now.GetValueOrDefault(conv, "");
        void Look(int times = 3)
        {
            for (var i = 0; i < times; i++)
            {
                typeof(Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
                Frames(2);
            }
        }
        void Switch(string name, Dictionary<string, string> shells)
        {
            now = [];
            Play(name);
            now = shells;
            Look();
        }
        (c.Shells, c.ShellsBefore, c.ShellCharacters) = ([], null, []);
        c.TellPopouts.Clear();
        c.Popouts.Clear();
        plugin.SyncPopouts();

        // As it was when every character shared them.
        c.Colours["ls1"] = 0xFF112233;
        c.Tabs.Add(
            new CustomTab
            {
                Id = "tab:77",
                Name = "Friends",
                From = ["ls1", "cw1"],
            }
        );
        c.Folders.Add(
            new TabFolder
            {
                Id = "77",
                Name = "Shells",
                Tabs = ["cw1", "ls2"],
            }
        );
        plugin.TabsChanged();
        Look();
        Ok("shells: nothing changes at first", c.Colours.GetValueOrDefault("ls1") == 0xFF112233 && c.Tabs[^1].From.Count == 2);
        Ok("shells: each is known", c.Shells.Count == 3, string.Join(", ", c.Shells.Keys));
        c.Colours["cw1"] = 0xFF445566;
        c.QuietShells.Add("ls2");
        plugin.ShowInHome("ls2", false);
        plugin.Window.TogglePop("ls1");
        plugin.Window.TogglePop("cw1");
        Frames(3);
        plugin.SaveQuietly();

        Switch("Tam Reed", alts);
        Ok("shells: another character starts with what was shared", c.Colours.GetValueOrDefault("ls1") == 0xFF112233);
        Ok(
            "shells: the same one is found under another number",
            c.Colours.GetValueOrDefault("cw2") == 0xFF445566 && !c.Colours.ContainsKey("cw1"),
            string.Join(", ", c.Colours.Keys)
        );
        Ok("shells: in your own tab as well", c.Tabs[^1].From.Order().SequenceEqual(["cw2", "ls1"]), string.Join(",", c.Tabs[^1].From));
        var folder = c.Folders.Find(f => f.Id == "77");
        Ok("shells: and in its folder", folder is { Tabs: ["cw2"] }, folder is null ? "gone" : string.Join(",", folder.Tabs));
        Ok("shells: what was set for one that isn't here is not", !c.QuietShells.Contains("ls2") && c.HomeFrom!.Contains("ls2"));
        c.Colours["ls1"] = 0xFF778899;
        TabFolders.Put(c.Folders, null, "cw2");
        plugin.Save();
        TabFolders.Tidy(c.Folders);

        Switch(first, mine);
        Ok(
            "shells: back to the first one's colours",
            c.Colours.GetValueOrDefault("ls1") == 0xFF112233 && c.Colours.GetValueOrDefault("cw1") == 0xFF445566
        );
        Ok("shells: hidden and out of Home again", c.QuietShells.Contains("ls2") && !c.HomeFrom!.Contains("ls2"));
        folder = c.Folders.Find(f => f.Id == "77");
        Ok(
            "shells: a folder that was empty elsewhere is still there",
            folder is { Tabs: ["ls2"] },
            folder is null ? "gone" : string.Join(",", folder.Tabs)
        );
        Ok("shells: popouts are back", c.Popouts.Order().SequenceEqual(["cw1", "ls1"]), string.Join(",", c.Popouts));

        // Leaving the first linkshell moves the others up.
        now = new() { ["ls1"] = "Quiet Harbour", ["cw3"] = "Moonlit Teahouse" };
        Look();
        Ok(
            "shells: a new number keeps its settings",
            c.QuietShells is ["ls1"] && !c.Colours.ContainsKey("ls1"),
            string.Join(",", c.QuietShells)
        );
        Ok("shells: a popout follows its linkshell", c.Popouts.Contains("cw3") && !c.Popouts.Contains("cw1"), string.Join(",", c.Popouts));
        Ok("shells: also its window", c.Docks.Exists(d => d.Find("cw3") is not null) && !c.Docks.Exists(d => d.Find("cw1") is not null));
        now = [];
        Look(4);
        Ok("shells: a moment without any changes nothing", c.QuietShells is ["ls1"]);

        c.Tabs.RemoveAll(t => t.Id == "tab:77");
        c.Folders.RemoveAll(f => f.Id == "77");
        plugin.TabsChanged();
        Ok("shells: a deleted tab is forgotten", !c.Shells.Values.Any(s => s.In.ContainsKey("tab:77") || s.In.ContainsKey("folder:77")));
        now = [];
        Play(first);
        c.Popouts.Clear();
        c.TellPopouts.Clear();
        c.QuietShells.Clear();
        foreach (var key in c.Colours.Keys.Where(Convs.IsLinkshell).ToList())
            c.Colours.Remove(key);
        c.HomeFrom = [.. Sources.AtFirst];
        (c.Shells, c.ShellsBefore, c.ShellCharacters) = ([], null, []);
        (plugin.ReadLinkshells, Names.LinkshellName) = (read, nameOf);
        plugin.TabsChanged();
        plugin.Store.Clear();
        plugin.Window.Open(Convs.Home);
        Frames(3);
    }

    private void TestShareTheme()
    {
        var c = plugin.Config;
        var (theme, colours) = (c.Theme, c.Colours.ToDictionary());
        SettingsPage("Theme", true);
        c.Theme = "Smoke";
        c.Colours[Convs.Company] = 0xFF00FF00;
        Click("Copy");
        Ok("share theme: copied", copied[^1].StartsWith("Murmur theme: Smoke fc=00ff00"), copied[^1]);
        c.Colours.Remove(Convs.Company);
        copied.Add("look: `Murmur theme: back=102030 side=0a1520 message=203040 text=ffffff faint=a0b0c0 accent=ffcc66 yell=112233`");
        Click("Paste");
        Frames(3);
        Shot("share-theme");
        Ok("share theme: pasted", c.Theme == Theme.OwnName && c.MyTheme.Bg == 0xFF302010 && c.Colours.ContainsKey("yell"), c.Theme);
        Click("Undo");
        Ok("share theme: undone", c.Theme == "Smoke" && !c.Colours.ContainsKey("yell"), c.Theme);
        // Further up there is a button with the same name for each.
        c.Theme = Theme.OwnName;
        foreach (var t in Theme.All)
        {
            c.MyTheme.Bg = 0xFF123456;
            Frames(3);
            var at = Paint.FindAll(t.Name).MaxBy(p => p.Y);
            ClickOn(at.X + 4, at.Y + 6);
            Frames(3);
            Ok($"share theme: reset to {t.Name}", c.MyTheme.Bg == t.Bg && c.Theme == Theme.OwnName, $"{at} {c.MyTheme.Bg:X} {c.Theme}");
        }

        Shot("reset-theme");
        SettingsPage("Colours");
        ImGui.GetIO().AddMousePosEvent(520, 400);
        Frames(2);
        for (var i = 0; i < 4; i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, -1);
            Frames(2);
        }

        Shot("channel-colours");
        Ok("settings: alliance has a colour of its own", Paint.Letters().Contains("Alliance"), Paint.Letters());
        c.Colours["alliance"] = 0xFF123456;
        plugin.Restyle();
        Ok(
            "settings: which alliance messages have",
            plugin.Theme.Colour(Convs.Party, Dalamud.Game.Text.XivChatType.Alliance) == 0xFF123456
                && plugin.Theme.Colour(Convs.Party) != 0xFF123456
        );
        c.Colours.Remove("alliance");
        plugin.Restyle();
        // Two rows of this page have an Off.
        var room = c.RoomLeft;
        SettingsPage("Text box");
        var off = Paint.FindAll("Off").MaxBy(p => p.Y);
        ClickOn(off.X + 4, off.Y + 6);
        Frames(3);
        Ok("settings: each Off is its own", c.RoomLeft == Murmur.RoomLeft.Off, $"{off} {c.RoomLeft}");
        c.RoomLeft = room;
        SettingsPage("Theme");
        c.Theme = "Smoke";
        Frames(3);
        copied.Add("just some text");
        Click("Paste");
        Ok("share theme: anything else does nothing", c.Theme == "Smoke" && Paint.Letters().Contains("Nothemetopaste"));
        c.Theme = theme;
        c.Colours.Clear();
        foreach (var (k, v) in colours)
            c.Colours[k] = v;
        plugin.Restyle();
        plugin.Settings.IsOpen = false;
        Frames(3);

        // The first with that name is on the line of "Share theme".
        void Click(string button)
        {
            var row = LineOf("Sharetheme");
            var x =
                row.X
                + Murmur.UI.Draw.Px(130)
                + (
                    button switch
                    {
                        "Copy" => 10,
                        "Paste" => 62,
                        _ => 118,
                    }
                );
            ClickOn(x, row.Y + 8);
            Frames(3);
        }
    }

    private void TestThemeText()
    {
        var c = new Configuration
        {
            Theme = Theme.OwnName,
            MyTheme = Theme.All[0].Copy(),
            Colours =
            {
                ["fc"] = 0xFF112233,
                ["ls3"] = 0xFF445566,
                ["job:tank"] = 0xFF778899,
            },
            PeopleColours = { ["Juno Farrow@Gilgamesh"] = 1 },
        };
        var text = ThemeText.Write(c);
        Ok("theme text: nothing about people or your own linkshells", !text.Contains("Juno") && !text.Contains("ls3"), text);
        var read = ThemeText.Read("try this\r\n```\r\n" + text.ToUpperInvariant() + "\r\n```");
        Ok(
            "theme text: comes back the same",
            read?.Own is { } o && o.Bg == c.MyTheme.Bg && o.Accent == c.MyTheme.Accent && read.Colours.Count == 2,
            text
        );
        var other = new Configuration { Colours = { ["ls1"] = 5, ["party"] = 6 } };
        read!.Use(other);
        Ok(
            "theme text: using it replaces the shared colours only",
            other.Theme == Theme.OwnName && other.Colours.Count == 3 && other.Colours["ls1"] == 5 && other.Colours["fc"] == 0xFF112233
        );
        c.Theme = "Paper";
        Ok("theme text: a built-in one goes by name", ThemeText.Read(ThemeText.Write(c)) is { Name: "Paper", Own: null, Colours.Count: 2 });
        foreach (
            var bad in new[]
            {
                "",
                "hello",
                "Murmur theme:",
                "Murmur theme: back=102030",
                "Murmur theme: back=zzzzzz",
                new string('x', 9000) + text,
            }
        )
            Ok("theme text: not from " + bad[..Math.Min(30, bad.Length)], ThemeText.Read(bad) is null);
    }

    private void TestCharacters()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow";
        var (w, c, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        var (hers, his) = (Convs.Tell(Hale, here), Convs.Tell(Juno, here));
        var first = character;
        string Popped() => string.Join(" ", c.Popouts.Order());

        c.Popouts.Clear();
        plugin.SyncPopouts();
        Say(XivChatType.TellIncoming, Hale, "one");
        Say(XivChatType.TellIncoming, Juno, "two");
        w.TogglePop(hers);
        w.TogglePop(his);
        w.TogglePop(Convs.Company);
        Frames(3);
        // Both tells in one window, side by side with the free company.
        var into = c.Docks.First(d => d.Find(hers) is not null);
        foreach (var other in new[] { his, Convs.Company })
        {
            var from = c.Docks.First(d => d.Find(other) is not null);
            Docks.Drop(c.Docks, from, into.Find(hers)!, other == his ? DockSide.Middle : DockSide.Right);
        }
        plugin.SyncPopouts();
        plugin.SaveQuietly();
        Frames(3);
        var all = Popped();
        string Shape() => string.Join(" ", c.Docks.Select(d => string.Join("|", d.Root.Leaves().Select(l => string.Join("+", l.Tabs)))));
        var shape = Shape();
        Ok("characters: three popouts in one window", c.Docks.Count == 1 && all.Split(' ').Length > 2, shape);

        w.Open(Convs.Home);
        w.Input.SetTarget(Target.Say);
        w.Input.SetText("half a thought", 14);
        var box = plugin.Panels.All[hers].Input;
        box.SetText("half a tell", 11);
        typeof(Plugin).GetMethod("SaveDrafts", Any)!.Invoke(plugin, [true]);
        Play("Tam Reed");
        Ok("characters: the tells stay with who had them", Popped() == Convs.Company, Popped());
        Ok("characters: the free company is still popped out", plugin.IsPopped(Convs.Company) && !plugin.IsPopped(hers));
        Ok("characters: nothing of it in the other one's box", w.Input.Text.Length == 0, w.Input.Text);
        var mine = Convs.Tell("Nell Ashby", here);
        Say(XivChatType.TellIncoming, "Nell Ashby", "hi");
        w.TogglePop(mine);
        Frames(3);
        Play(first);
        Ok("characters: they are back with the first one", Popped() == all, Popped());
        Ok(
            "characters: what they were writing is back too",
            w.Input.Text == "half a thought" && plugin.Panels.All[hers].Input.Text == "half a tell",
            (w.Input.Text, plugin.Panels.All[hers].Input.Text)
        );
        Ok("characters: in the same window as before", Shape() == shape, Shape());
        Play("Tam Reed");
        Ok("characters: and the other one has theirs", plugin.IsPopped(mine) && !plugin.IsPopped(his), Popped());
        w.TogglePop(mine);
        Frames(3);
        Play(first);
        c.Popouts.Clear();
        c.TellPopouts.Clear();
        c.Drafts.Clear();
        w.Input.SetText("", 0);
        plugin.SyncPopouts();
        plugin.Store.Clear();
        w.Open(Convs.Home);
        Frames(3);
    }
}
