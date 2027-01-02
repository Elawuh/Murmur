using System.Diagnostics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // An evening with tells from forty people.
    private void TestManyTells()
    {
        var (w, c, store) = (plugin.Window, plugin.Config, plugin.Store);
        string[] first = ["Juno", "Sela", "Hale", "Miri", "Corin", "Wren", "Hazel", "Nell"];
        string[] last = ["Farrow", "Marsh", "Winter", "Ashdown", "Bly"];
        var who = last.SelectMany(l => first.Select(f => $"{f} {l}")).ToList();
        string Of(int i) => Convs.Tell(who[i], plugin.HomeWorld);
        List<string> Tabs() => w.Every().Where(Convs.IsTell).ToList();
        void Read(params int[] but)
        {
            for (var i = 0; i < who.Count; i++)
                if (!but.Contains(i))
                {
                    store.MarkRead(Of(i));
                    plugin.Unnoticed.Opened(Of(i));
                }
        }

        store.Clear();
        c.Folders.Clear();
        (c.TellWindow, c.TellFolder) = (false, false);
        plugin.Save();
        w.Open(Convs.Home);
        Frames(20);
        foreach (var n in who)
            Say(XivChatType.TellIncoming, n, "hello from " + n);
        // One every minute, as the clock only has seconds.
        for (var i = 0; i < who.Count; i++)
            typeof(Murmur.Store.ChatMessage).GetProperty("Time")!.SetValue(store.Get(Of(i))[^1], DateTime.Now.AddMinutes(i - 45));
        Frames(4);
        Ok("many tells: no limit at first", c.MostTells == 0 && Tabs().Count == 40 && Tabs()[0] == Of(39), Tabs().Count);
        Shot("9k-many-tells");
        w.Open(Of(0));
        Frames(3);
        Ok("many tells: the oldest opens", w.View == Of(0) && Paint.Letters().Contains("hellofromJunoFarrow"), w.View);

        // With a limit.
        w.Open(Convs.Home);
        Read(3);
        plugin.Previews.DropTells();
        Frames(4);
        var many = Took();
        c.MostTells = 8;
        plugin.Save();
        Frames(4);
        var few = Took();
        Console.WriteLine($"window checks: a frame takes {few:0.00} ms with 9 tells and {many:0.00} ms with 40");
        Ok("many tells: no slower", many < few + 0.6, $"{few} {many}");
        w.NewFolder("Friends", Of(1));
        Frames(3);
        Ok(
            "many tells: with a limit the newest, what is unread and your folders",
            Tabs().Order().SequenceEqual(Enumerable.Range(32, 8).Append(1).Append(3).Select(Of).Order()),
            string.Join(" ", Tabs())
        );
        w.Open(Of(5));
        Frames(3);
        Ok("many tells: and the open one", Tabs().Count == 11 && Tabs().Contains(Of(5)), Tabs().Count);
        w.Open(Convs.Home);
        Frames(3);
        Ok("many tells: as long as it's open", Tabs().Count == 10 && !Tabs().Contains(Of(5)), Tabs().Count);
        Ok("many tells: nothing is lost", store.Tells.Count() == 40 && store.Get(Of(5)).Count == 1);

        // In a window of their own.
        var popped = 0.0;
        foreach (var (most, there) in new[] { (0, 40), (8, 10) })
        {
            c.MostTells = most;
            (c.TellWindow, c.TellsEach) = (true, false);
            plugin.Panels.Gather();
            Frames(6);
            var tells = c.Popouts.Count(Convs.IsTell);
            Ok($"many tells: in one popout, {most}", tells == there, tells);
            if (most == 0)
            {
                Shot("9l-many-tells-popout");
                popped = Took();
            }
            else
            {
                var less = Took();
                Console.WriteLine($"window checks: in a popout {less:0.00} ms with 10 and {popped:0.00} ms with 40");
                Ok("many tells: no slower in a popout", popped < less + 1, $"{less} {popped}");
                Say(XivChatType.TellIncoming, "Ivy Lockhart", "one more");
                Frames(4);
                var now = c.Popouts.Where(Convs.IsTell).ToList();
                Ok(
                    "many tells: a new one takes the place of an old one",
                    now.Count <= 10 && now.Contains(Convs.Tell("Ivy Lockhart", plugin.HomeWorld)) && now.Contains(Of(3)),
                    string.Join(" ", now)
                );
            }

            plugin.Panels.Scatter(each: true);
            c.TellWindow = false;
            Frames(4);
        }

        SettingsPage("Tells", open: true);
        var pick = Paint.Find("15 newest") ?? Paint.Find("15")!.Value;
        ClickOn(pick.X + 4, pick.Y + 6);
        Frames(3);
        Shot("9p-many-tells-setting");
        Ok("many tells: the limit can be picked", c.MostTells == 15, c.MostTells);
        plugin.Settings.IsOpen = false;
        plugin.Config.FoldedSettings.Clear();
        c.MostTells = 0;
        c.Folders.Clear();
        c.TabOrder.Clear();
        c.Docks.RemoveAll(d => d.Tells);
        plugin.Save();
        store.Clear();
        Frames(4);

        double Took()
        {
            List<double> each = [];
            for (var i = 0; i < 40; i++)
            {
                var at = Stopwatch.GetTimestamp();
                Frames(1);
                each.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            }

            return each.Order().ElementAt(20);
        }
    }
}
