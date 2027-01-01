using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestHomeChoice()
    {
        const string Hale = "Hale Winter";
        var (w, c, store) = (plugin.Window, plugin.Config, plugin.Store);
        string[] Home() => store.Get(Convs.Home).Select(m => m.Text).ToArray();
        store.Clear();
        w.Open(Convs.Home);
        Say(XivChatType.Say, Hale, "near you");
        Say(XivChatType.CrossLinkShell1, Hale, "busy shell");
        Say(XivChatType.FreeCompany, Hale, "company");
        Frames(3);
        Ok("home: everything to begin with", Home() is ["near you", "busy shell", "company"], string.Join(",", Home()));
        plugin.ShowInHome("cw1", false);
        Frames(3);
        Ok("home: a channel left out is gone at once", Home() is ["near you", "company"] && !Paint.Letters().Contains("busyshell"));
        Say(XivChatType.CrossLinkShell1, Hale, "more of it");
        Say(XivChatType.Say, Hale, "still here");
        Frames(3);
        Ok("home: also its new messages", Home() is ["near you", "company", "still here"] && !Paint.Letters().Contains("moreofit"));
        Ok("home: its own tab counts them", store.Unread("cw1") == 1 && store.Get("cw1").Count == 2, store.Unread("cw1"));
        Ok("home: looking at Home doesn't mark it as read", store.Unread("cw1") == 1);
        plugin.ShowInHome("cw1", true);
        Frames(3);
        Ok(
            "home: back in its old place",
            Home() is ["near you", "busy shell", "company", "more of it", "still here"],
            string.Join(",", Home())
        );
        Ok("home: as it was before", c.HomeFrom!.ToHashSet().SetEquals(Sources.AtFirst));

        var tell = Convs.Tell(Hale, plugin.HomeWorld);
        Say(XivChatType.TellIncoming, Hale, "psst");
        Frames(3);
        Ok("home: no tells unless you want them", !Home().Contains("psst") && store.Unread(tell) == 1);
        plugin.ShowInHome(Sources.Tells, true);
        Frames(3);
        Ok("home: with tells", Home()[^1] == "psst" && Paint.Letters().Contains("psst"), string.Join(",", Home()));
        Ok("home: which are read there", store.Unread(tell) == 0 && store.Unread(Convs.Home) == 0, store.Unread(tell));
        Say(XivChatType.TellIncoming, Hale, "over here");
        Frames(3);
        Ok("home: also new ones", Home()[^1] == "over here" && store.Unread(tell) == 0 && store.Get(tell).Count == 2);
        Shot("99-home-tells");
        plugin.ShowInHome(Sources.Tells, false);
        Frames(3);
        Ok("home: and without them again", !Paint.Letters().Contains("psst") && store.Get(tell).Count == 2);

        Say(XivChatType.Yell, Hale, "loud one");
        Say(XivChatType.Echo, "", "echo here");
        Say(XivChatType.SystemMessage, "", "system says");
        Frames(3);
        Ok("home: no alerts or log unless you want them", !Home().Contains("echo here") && !Home().Contains("system says"));
        plugin.ShowInHome(Convs.Alerts, true);
        plugin.ShowInHome(Convs.Log, true);
        Frames(3);
        Shot("99-home-alerts");
        Ok("home: with them, in their place", Home()[^3..] is ["loud one", "echo here", "system says"], string.Join(",", Home()));
        Ok("home: and on the screen", Paint.Letters().Contains("echohere") && Paint.Letters().Contains("systemsays"), Paint.Letters());
        Ok("home: which are read there too", store.Unread(Convs.Alerts) == 0, store.Unread(Convs.Alerts));
        plugin.ShowInHome(Sources.Yell, false);
        Frames(3);
        Ok("home: yells can go without the rest of nearby", !Home().Contains("loud one") && Home().Contains("near you"));
        plugin.ShowInHome(Convs.Alerts, false);
        plugin.ShowInHome(Convs.Log, false);
        plugin.ShowInHome("alerts:debug", true);
        Say(XivChatType.Debug, "", "plugin says");
        Say(XivChatType.Echo, "", "echo again");
        Frames(3);
        Ok("home: only debug", Home().Contains("plugin says") && !Home().Contains("echo again"), string.Join(",", Home()));
        Ok("home: the others still count as new", store.Unread(Convs.Alerts) == 1, store.Unread(Convs.Alerts));
        plugin.Settings.EditTab("");
        Frames(4);
        var drop = LineOf("GamelogNone");
        ClickOn(drop.X + 180, drop.Y + 8);
        Frames(4);
        Shot("100-home-kinds");
        Ok("home: the kinds are listed", Paint.Letters().Contains("NPCdialogue") && Paint.Letters().Contains("Loot"), Paint.Letters());
        var loot = LineOf("Loot");
        ClickOn(loot.X + 5, loot.Y + 8);
        Frames(3);
        Ok("home: and can be ticked", c.HomeFrom!.Contains("log:loot") && !c.HomeFrom!.Contains(Convs.Log), string.Join(",", c.HomeFrom!));
        plugin.Settings.IsOpen = false;
        Frames(3);
        plugin.ShowInHome(Convs.Alerts, false);
        plugin.ShowInHome(Convs.Log, false);
        plugin.ShowInHome(Sources.Yell, true);

        plugin.Settings.EditTab("");
        Frames(4);
        Shot("100-home-choice");
        Ok("home: the choice is in the settings", Paint.Letters().Contains("Channelsyouleaveout") && Paint.Letters().Contains("Gamelog"));
        var page = LineOf("Channelsyouleaveout");
        ImGui.GetIO().AddMousePosEvent(page.X + 20, page.Y);
        Frames(2);
        ImGui.GetIO().AddMouseWheelEvent(0, -50);
        Frames(6);
        Shot("100-popouts");
        Ok(
            "home: popouts come last",
            Paint.Letters().Contains("Fadeafter") && Paint.Letters().Contains("Savecurrentlayout"),
            Paint.Letters()
        );
        plugin.Settings.IsOpen = false;
        store.Clear();
        Frames(3);
    }

    private void TestMentions()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow";
        var (w, store, io, here, today) = (plugin.Window, plugin.Store, ImGui.GetIO(), plugin.HomeWorld, DateTime.Today);
        bool Shows() => Paint.Letters().Contains("Mentions");
        void Until(Func<bool> done)
        {
            for (var i = 0; i < 300 && !done(); i++)
            {
                Frames(1);
                Thread.Sleep(5);
            }
            Frames(4);
        }
        void Go(string letters, string tip)
        {
            Frames(2);
            var line = LineOf(letters);
            for (var x = line.X + 10; x < line.X + 420; x += 4)
            {
                io.AddMousePosEvent(x, line.Y + 4);
                Frames(2);
                if (!Paint.Letters().Contains(tip))
                    continue;
                ClickOn(x + 2, line.Y + 4);
                break;
            }
            io.AddMousePosEvent(890, 20);
            Frames(4);
        }

        store.Clear();
        plugin.RefreshHighlights();
        w.Open(Convs.Home);
        Say(XivChatType.Say, Hale, "nothing special");
        Frames(3);
        var rail = (IEnumerable<string>)typeof(ChatWindow).GetMethod("Rail", Any)!.Invoke(w, [])!;
        Ok("mentions: no tab without any", !rail.Contains(Convs.Mentions));
        Say(XivChatType.FreeCompany, Juno, "is Wren around?");
        for (var i = 0; i < 40; i++)
            Say(XivChatType.FreeCompany, i % 2 == 0 ? Hale : Juno, "company talk " + i);
        w.Open(Convs.Near);
        Say(XivChatType.CrossLinkShell1, Hale, "ask Wren about it");
        Say(XivChatType.TellIncoming, Hale, "hi Wren");
        Frames(3);
        Ok("mentions: the tab is there now", rail.Contains(Convs.Mentions));
        Ok("mentions: one new, the other was seen in Home", store.Unread(Convs.Mentions) == 1, store.Unread(Convs.Mentions));
        w.Open(Convs.Mentions);
        Frames(3);
        Ok(
            "mentions: both, but not the tell",
            store.Get(Convs.Mentions).Select(m => m.Text).ToArray() is ["is Wren around?", "ask Wren about it"]
        );
        Ok("mentions: seen now, its channel still has it", store.Unread(Convs.Mentions) == 0 && store.Unread("cw1") == 1);
        Ok("mentions: titled", Shows());
        Shot("101-mentions");
        Go("isWrenaround", "ShowitinFreeCompany");
        Ok("mentions: the button leads to the channel", w.View == Convs.Company, w.View);
        Ok(
            "mentions: right to the message",
            Paint.Letters() is var there && there.Contains("isWrenaround") && !there.Contains("companytalk39"),
            there
        );
        Shot("102-mention-there");
        Frames(200);
        Ok("mentions: it stays there", Paint.Letters().Contains("isWrenaround"));
        Say(XivChatType.FreeCompany, plugin.PlayerName, "I'm Wren");
        Ok("mentions: your own don't count", store.Get(Convs.Mentions).Count == 2);

        w.Open(Convs.Near);
        Say(XivChatType.FreeCompany, Juno, "Wren again");
        w.Open(Convs.Company);
        Frames(3);
        Ok("mentions: reading the channel is enough", store.Unread(Convs.Mentions) == 0, store.Unread(Convs.Mentions));

        w.TogglePop(Convs.Company);
        Frames(4);
        w.Open(Convs.Mentions);
        Go("isWrenaround", "ShowitinFreeCompany");
        Ok("mentions: also in a popout", w.View == Convs.Mentions && Paint.Letters().Split("isWrenaround").Length == 3, w.View);
        w.TogglePop(Convs.Company);
        Frames(4);

        // One that was said long before what is loaded.
        plugin.History.DeleteAll();
        store.Clear();
        ChatMessage Old(DateTime time, string text, string name = Juno) =>
            new()
            {
                Time = time,
                Type = XivChatType.Say,
                Conv = Convs.Near,
                Name = name,
                World = here,
                Body = Encoding.UTF8.GetBytes(text),
                Text = text,
                Mention = text.Contains("Wren"),
            };
        plugin.History.Add(plugin.Character, Old(today.AddDays(-4), "Wren was here"));
        for (var i = 0; i < 700; i++)
            plugin.History.Add(plugin.Character, Old(today.AddDays(-3).AddSeconds(i), "say " + i, i % 2 == 0 ? Hale : Juno));
        Saved();
        var lines = plugin.Config.LoadLines;
        plugin.Config.LoadLines = 50;
        typeof(Murmur.Plugin).GetProperty("Character")!.SetValue(plugin, "");
        typeof(Murmur.Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
        Frames(3);
        w.Open(Convs.Mentions);
        Frames(3);
        plugin.Older.Ask(Convs.Mentions);
        Until(() => plugin.Older.With(Convs.Mentions).Count > 0);
        Ok("mentions: older ones come from the saved chat", plugin.Older.With(Convs.Mentions) is [{ Text: "Wren was here" }]);
        Go("Wrenwashere", "ShowitinNearby");
        Until(() => Paint.Letters().Contains("Wrenwashere"));
        Ok(
            "mentions: and their channel is read back to there",
            w.View == Convs.Near && plugin.Older.With(Convs.Near).Count == 701,
            plugin.Older.With(Convs.Near).Count
        );
        Ok(
            "mentions: right on it",
            Paint.Letters().Contains("Wrenwashere") && Paint.Letters().Contains("say0") && !Paint.Letters().Contains("say699"),
            Paint.Letters()
        );
        Shot("103-mention-older");

        plugin.Config.LoadLines = lines;
        plugin.History.DeleteAll();
        store.Clear();
        w.Open(Convs.Mentions);
        Frames(3);
        Ok("mentions: says so when there are none", Paint.Letters().Contains("Nobodyhassaidyourname"));
        w.Open(Convs.Home);
        Frames(3);
    }
}
