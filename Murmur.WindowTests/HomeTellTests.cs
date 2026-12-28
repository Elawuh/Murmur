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
        TestTellsApart(sela, hale);
        w.Open(Convs.Home);
        plugin.Store.Clear();
        plugin.Previews.DropTells();
        c.HiddenTabs.Clear();
        plugin.Save();
        Frames(3);
    }

    private void TestTellsApart(string sela, string hale)
    {
        var (w, c) = (plugin.Window, plugin.Config);
        var tab = CustomTab.New(c.Tabs);
        tab.From = [Sources.Tells, Convs.Party];
        c.Tabs.Add(tab);
        plugin.TabsChanged();
        plugin.ShowInHome(Sources.Tells, true);
        w.Open(Convs.Home);
        bool In(string view, string tell) => plugin.Store.Get(view).Any(m => m.Conv == tell);
        c.Popouts.Add(sela);
        plugin.SyncPopouts();
        Frames(3);
        Ok("tells apart: off, popped out ones are in Home as well", In(Convs.Home, sela) && In(tab.Id, sela));
        c.PoppedTellsApart = true;
        plugin.KeepTellsApart();
        Ok("tells apart: on, only in their popout", !In(Convs.Home, sela) && !In(tab.Id, sela) && plugin.Store.Get(sela).Count > 0);
        Ok("tells apart: the others stay", In(Convs.Home, hale) && In(tab.Id, hale));
        Say(XivChatType.TellIncoming, "Sela Marsh", "just between us");
        Say(XivChatType.TellIncoming, "Hale Winter", "and for Home");
        Frames(3);
        Ok("tells apart: new ones too", !In(Convs.Home, sela) && plugin.Store.Get(Convs.Home)[^1].Conv == hale);

        c.TellFolder = true;
        plugin.Save();
        Frames(3);
        Ok("tells apart: a folder in the main window doesn't count", In(Convs.Home, hale));
        c.Popouts.Add(c.Tells.Key());
        plugin.SyncPopouts();
        Ok("tells apart: a folder that is popped out does", !In(Convs.Home, hale) && !In(tab.Id, hale));
        c.Popouts.Remove(c.Tells.Key());
        c.TellFolder = false;
        plugin.SyncPopouts();
        plugin.Save();
        Ok("tells apart: and they come back", In(Convs.Home, hale) && !In(Convs.Home, sela));

        // A channel the popout isn't for.
        var (box, before) = (plugin.Panels.All[sela].Input, sent.Count);
        foreach (var asTyped in new[] { true, false })
        {
            c.SwitchAsTyped = asTyped;
            box.Focus();
            Frames(8);
            var there = box.Active;
            Type("/p");
            Press(ImGuiKey.Enter);
            Frames(12);
            Ok(
                "popout: /p goes on in the main window, and still types",
                there && w.Input is { Active: true, Target.Chan: Chan.Party } && box.Target.Chan == Chan.Tell && !box.HasText,
                $"{there} {w.Input.Active} {w.Input.Target} {box.Active}"
            );
            Ok("popout: and the game hears nothing of it", sent.Count == before, sent[^1]);
            foreach (var (line, chan) in new[] { ("/s", Chan.Say), ("/fc", Chan.FreeCompany), ("/p", Chan.Party), ("/p", Chan.Party) })
            {
                Type(line);
                Press(ImGuiKey.Enter);
                Frames(12);
                Ok($"{line} and Enter keeps typing", w.Input.Active && w.Input.Target.Chan == chan && !w.Input.HasText, w.Input.Target);
            }
        }

        c.SwitchAsTyped = true;
        Type("/s ");
        Frames(12);
        Ok("/s and a space keeps typing", w.Input.Active && w.Input.Target.Chan == Chan.Say);
        Press(ImGuiKey.Escape);

        // As a list, your own name isn't needed next to who it is to.
        var had = c.Layout;
        c.Layout = Murmur.Layout.Rows;
        plugin.Restyle();
        Say(XivChatType.TellOutgoing, "Hale Winter", "on my way");
        Frames(5);
        Shot("9n-tells-in-rows");
        Ok("rows: your own tells go without your name", Paint.Letters().Contains("ToHaleonmyway"), Paint.Letters());
        Ok("rows: theirs keep it", Paint.Letters().Contains("HaleWinterandforHome"), Paint.Letters());
        w.Open(hale);
        Frames(5);
        Shot("9o-tell-in-rows");
        Ok(
            "rows: in the tell itself both are named",
            Paint.Letters().Contains(plugin.PlayerName.Replace(" ", "") + "onmyway"),
            Paint.Letters()
        );
        c.Layout = had;
        plugin.Restyle();
        c.PoppedTellsApart = false;
        c.Popouts.Clear();
        c.Tabs.Remove(tab);
        plugin.TabsChanged();
        plugin.ShowInHome(Sources.Tells, false);
        w.Open(Convs.Home);
        Frames(3);
    }
}
