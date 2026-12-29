using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestTellsAtHome()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        plugin.Store.Clear();
        plugin.Store.Closed.Clear();
        c.Popouts.Clear();
        c.TellWindow = true;
        plugin.SyncPopouts();
        w.Open(Convs.Home);
        Frames(3);
        var sela = Convs.Tell("Sela Marsh", plugin.HomeWorld);
        var hale = Convs.Tell("Hale Winter", plugin.HomeWorld);
        Say(XivChatType.TellIncoming, "Sela Marsh", "are you there");
        Frames(5);
        Ok("tells at home: a tell has its window first", plugin.IsPopped(sela) && !Paint.Letters().Contains("Replyto"));

        plugin.TellTabs(false);
        Frames(5);
        bool Tab() => w.Every().Any(Convs.IsTell);
        Ok("tells at home: turned off, no tabs or windows are left", !Tab() && !plugin.IsPopped(sela) && !c.Popouts.Any(Convs.IsTell));
        Ok(
            "tells at home: they are in Home",
            plugin.Store.Get(Convs.Home).Any(m => m.Conv == sela) && !c.HomeFrom!.Contains(Sources.Tells)
        );
        Say(XivChatType.TellIncoming, "Hale Winter", "a new one");
        Frames(5);
        Ok("tells at home: a new one opens nothing", !Tab() && c.Popouts.Count == 0 && w.View == Convs.Home);
        Shot("9l-tells-at-home");

        w.Open(Convs.Home);
        Ok("tells at home: clicking Home is noticing them", plugin.Unseen(Convs.Home) == 0, plugin.Unseen(Convs.Home));
        w.Open(Convs.Alerts);
        Frames(3);
        plugin.Previews.DropTells();
        Say(XivChatType.TellIncoming, "Hale Winter", "while you look at something else");
        Frames(4);
        Ok("tells at home: Home counts it", plugin.Unseen(Convs.Home) == 1, plugin.Unseen(Convs.Home));
        Ok("tells at home: and flashes", plugin.Waits(Convs.Home));
        Shot("9m-tells-at-home-new");
        w.Answer(hale);
        Frames(4);
        Ok(
            "tells at home: answering goes to Home, to that person",
            w.View == Convs.Home && w.Input.Target is { Chan: Chan.Tell, Name: "Hale Winter" },
            w.View + " " + w.Input.Target
        );
        Ok("tells at home: which reads it", plugin.Unseen(Convs.Home) == 0 && !plugin.Waits(Convs.Home), plugin.Unseen(Convs.Home));
        w.Open(Convs.Alerts);
        w.GoTo(plugin.Store.Get(sela)[0]);
        Frames(3);
        Ok("tells at home: a found one is shown there", w.View == Convs.Home, w.View);

        plugin.TellTabs(true);
        Frames(6);
        Ok("tells at home: back on, the window returns", plugin.IsPopped(sela) && plugin.IsPopped(hale));
        Ok("tells at home: and Home is as it was", !plugin.Store.Get(Convs.Home).Any(m => Convs.IsTell(m.Conv)));
        c.TellWindow = false;
        c.Popouts.Clear();
        plugin.SyncPopouts();
        Frames(3);
        w.Open(sela);
        plugin.TellTabs(false);
        Frames(4);
        Ok("tells at home: turned off while one is open", w.View == Convs.Home && !Tab(), w.View);
        plugin.TellTabs(true);
        Frames(4);
        Ok("tells at home: and the tabs are back", w.Every().Count(Convs.IsTell) == 2);
        w.Open(Convs.Home);
        plugin.Store.Clear();
        plugin.Previews.DropTells();
        c.HiddenTabs.Clear();
        plugin.Save();
        Frames(3);
    }
}
