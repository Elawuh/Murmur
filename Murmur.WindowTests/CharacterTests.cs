using System.Numerics;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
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

    private void TestCharacters()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow";
        var (w, c, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        var (hers, his) = (Convs.Tell(Hale, here), Convs.Tell(Juno, here));
        var first = character;
        void Play(string name)
        {
            foreach (var n in new[] { "", name })
            {
                character = n;
                typeof(Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
                Frames(3);
            }
        }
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
