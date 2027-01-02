using System.Numerics;
using System.Reflection;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Store;

public sealed unsafe partial class WindowTests
{
    // Tells from before everything that is loaded at login.
    private void TestKeptTells()
    {
        var (c, first, today) = (plugin.Config, character, DateTime.Today);
        var (lines, days, apart, window) = (c.LoadLines, c.TellDays, c.TellsApart, c.TellWindow);
        var world = plugin.HomeWorld;
        var (weeks, night, shut, never) = (
            Convs.Tell("Hale Winter", world),
            Convs.Tell("Juno Farrow", world),
            Convs.Tell("Sela Marsh", world),
            Convs.Tell("Miri Ashdown", world)
        );
        void Put(DateTime time, string conv, string name, string text) =>
            plugin.History.Add(
                plugin.Character,
                new ChatMessage
                {
                    Time = time,
                    Type = Convs.IsTell(conv) ? XivChatType.TellIncoming : XivChatType.Say,
                    Conv = conv,
                    Name = name,
                    World = world,
                    Body = System.Text.Encoding.UTF8.GetBytes(text),
                    Text = text,
                }
            );
        HashSet<string> Tabs() => plugin.ShownTells().ToHashSet();
        string Names() => string.Join(", ", Tabs());

        plugin.History.DeleteAll();
        plugin.Store.Clear();
        c.ClosedTells.Clear();
        c.Popouts.Clear();
        (c.TellsApart, c.TellDays, c.TellWindow) = (true, 0, true);
        plugin.Save();
        plugin.SyncPopouts();
        Put(today.AddDays(-20).AddHours(20), weeks, "Hale Winter", "three weeks ago");
        // Only the last days are looked through at login.
        for (var d = 2; d < 19; d++)
            Put(today.AddDays(-d).AddHours(12), Convs.Near, "Hale Winter", "day " + d);
        Put(today.AddDays(-1).AddHours(8), night, "Juno Farrow", "sleep well");
        Put(today.AddDays(-1).AddHours(9), shut, "Sela Marsh", "see you");
        Saved();
        c.LoadLines = 1000;
        Play(first);
        Ok("kept tells: all there at first", Tabs().SetEquals([weeks, night, shut]), Names());
        plugin.Store.HideTell(shut, DateTime.Now);
        c.Popouts.Add(night);
        plugin.Save();
        plugin.SyncPopouts();
        Frames(3);

        Put(today.AddDays(-1).AddHours(10), never, "Miri Ashdown", "from somewhere else");
        for (var i = 0; i < 150; i++)
            Put(today.AddDays(-1).AddHours(11).AddSeconds(i), Convs.Near, "Hale Winter", "say " + i);
        Saved();
        c.LoadLines = 100;
        for (var time = 1; time <= 2; time++)
        {
            Play(first);
            Ok($"kept tells: still there after a busy night, {time}", Tabs().SetEquals([weeks, night]), Names());
            Ok($"kept tells: in the order they were written in, {time}", plugin.Store.Tells.SequenceEqual([night, weeks]), Names());
            Ok($"kept tells: so is the popout, {time}", c.Popouts.Contains(night) && plugin.Panels.All.ContainsKey(night), c.Popouts.Count);
            Ok(
                $"kept tells: nothing else from back then, {time}",
                plugin.Store.Get(Convs.Near).Count == 100 && plugin.Store.Get(never).Count == 0
            );
        }

        Ok("kept tells: with what was said", plugin.Store.Get(night) is [{ Text: "sleep well" }], plugin.Store.Get(night).Count);
        Ok("kept tells: the oldest waits to be read", plugin.Store.Get(weeks).Count == 0);
        Ok("kept tells: nothing new in them", plugin.Store.Tells.All(t => plugin.Store.Unread(t) == 0));
        plugin.Window.Open(weeks);
        for (var i = 0; i < 300 && plugin.Older.With(weeks).Count == 0; i++)
        {
            Frames(1);
            Thread.Sleep(5);
        }

        Frames(3);
        Ok("kept tells: and from weeks ago", Paint.Letters().Contains("threeweeksago"), plugin.Older.With(weeks).Count);
        Shot("kept-tell");
        plugin.Window.Open(Convs.Home);

        // Another character has its own.
        Play("Corin Bly");
        Ok("kept tells: not for another character", Tabs().Count == 0, Names());
        Play(first);
        Ok("kept tells: back again after that", Tabs().SetEquals([weeks, night]), Names());

        // The game was closed the hard way, right after the settings were saved.
        plugin.Save();
        typeof(Murmur.Plugin).GetProperty("Character")!.SetValue(plugin, "");
        typeof(Murmur.Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
        Frames(3);
        Ok("kept tells: also without logging out", Tabs().SetEquals([weeks, night]), Names());

        c.TellDays = 10;
        Play(first);
        Ok("kept tells: not longer than tells are kept", Tabs().SetEquals([night]), Names());

        c.SaveHistory = false;
        plugin.Save();
        Ok("kept tells: no names without saved chat", c.TellPopouts.Values.All(o => o.Open is null));
        c.SaveHistory = true;

        c.Popouts.Clear();
        c.ClosedTells.Clear();
        (c.LoadLines, c.TellDays, c.TellsApart, c.TellWindow) = (lines, days, apart, window);
        plugin.History.DeleteAll();
        plugin.Store.Clear();
        plugin.Save();
        plugin.SyncPopouts();
        Frames(3);
    }
}
