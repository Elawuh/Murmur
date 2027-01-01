using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Text;
using Dalamud.Plugin.Services;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private bool loggedOut;

    // The tab that Enter opens, alone and with a key held.
    private void TestEnterOpens()
    {
        var (w, c, store) = (plugin.Window, plugin.Config, plugin.Store);
        var here = plugin.HomeWorld;
        var held = new HashSet<VirtualKey>();
        var state = typeof(Svc).GetProperties(Any).Single(p => p.PropertyType == typeof(IKeyState));
        var before = state.GetValue(null);
        state.SetValue(null, Fake.Of<IKeyState>(("get_Item", a => a![0] is VirtualKey k && held.Contains(k)), ("set_Item", a =>
                {
                    if (a![0] is VirtualKey k && a[1] is false)
                        held.Remove(k);
                    return null;
                })));
        var keys = new KeyTakeover(plugin);
        var took = c.TakeKeys;
        c.TakeKeys = true;
        store.Clear();
        var tab = new CustomTab
        {
            Id = "tab:77",
            Name = "Raid night",
            From = [Sources.Say, Convs.Company],
            Reply = Convs.Company,
        };
        c.Tabs.Add(tab);
        plugin.TabsChanged();

        void Leave()
        {
            ClickOn(W - 3, 3);
            Frames(4);
        }

        bool With(params VirtualKey[] also)
        {
            Leave();
            keys.EnterWith(false);
            held.UnionWith([VirtualKey.RETURN, .. also]);
            var ours = keys.EnterWith(false);
            Ok("enter: the game " + (ours ? "doesn't get" : "gets") + " the key", held.Contains(VirtualKey.RETURN) != ours);
            held.Clear();
            keys.EnterWith(false);
            Frames(4);
            return ours;
        }

        w.Open(Convs.Near);
        Leave();
        Ok("enter: opens the chat as it was", !w.EnterTo("") && w.View == Convs.Near);
        Ok("enter: with Shift it is the game's", !With(VirtualKey.SHIFT) && w.View == Convs.Near && !w.Input.Active);

        c.EnterOpens[""] = tab.Id;
        Ok("enter: opens the chosen tab", w.EnterTo(""));
        Frames(4);
        Ok(
            "enter: ready to type in its channel",
            w.View == tab.Id && w.Input.Active && w.Input.Target.Chan == Chan.FreeCompany,
            $"{w.View} {w.Input.Active} {w.Input.Target}"
        );
        w.Input.SetTarget(new Target(Chan.Party));
        Leave();
        w.EnterTo("");
        Frames(4);
        Ok("enter: keeps the channel when that tab is open already", w.Input.Active && w.Input.Target.Chan == Chan.Party, w.Input.Target);
        w.Reset();
        Ok("enter: the chat starts there too", w.View == tab.Id, w.View);

        c.EnterOpens["Shift"] = Convs.AnyTell;
        c.EnterOpens["Ctrl"] = Convs.Near;
        Ok("enter: Shift for a tell, when there was none", With(VirtualKey.SHIFT) && w.View == tab.Id && w.Input.Active, w.View);
        void Tell(string name, DateTime time, bool mine = false) =>
            store.Add(
                new ChatMessage
                {
                    Time = time,
                    Type = mine ? XivChatType.TellOutgoing : XivChatType.TellIncoming,
                    Conv = Convs.Tell(name, here),
                    Name = mine ? plugin.PlayerName : name,
                    World = here,
                    Body = [],
                    Text = "hello",
                    Mine = mine,
                    Old = true,
                }
            );
        w.Open(Convs.Near);
        Tell("Sela Marsh", DateTime.Now.AddDays(-1));
        Ok("enter: not a tell from another day", With(VirtualKey.SHIFT) && w.View == Convs.Near && w.Input.Active, w.View);
        c.EnterOpens[Configuration.Otherwise + "Shift"] = tab.Id;
        Ok("enter: or a tab of your choice then", With(VirtualKey.SHIFT) && w.View == tab.Id && w.Input.Active, w.View);
        c.EnterOpens[Configuration.Otherwise + "Shift"] = Convs.AnyTell;
        w.Open(Convs.Near);
        Ok("enter: or an older tell", With(VirtualKey.SHIFT) && w.Input.Target is { Chan: Chan.Tell, Name: "Sela Marsh" }, w.Input.Target);
        c.EnterOpens["Ctrl"] = "ls5";
        c.EnterOpens[Configuration.Otherwise] = c.EnterOpens[Configuration.Otherwise + "Ctrl"] = Convs.Party;
        Ok("enter: the same for a linkshell you left", With(VirtualKey.CONTROL) && w.View == Convs.Party && w.Input.Active, w.View);
        c.HiddenTabs.Add(Convs.Company);
        c.EnterOpens[""] = Convs.Company;
        w.Open(Convs.Near);
        Ok("enter: and for a hidden tab", w.EnterTo("") && w.View == Convs.Party, w.View);
        w.Open(Convs.Near);
        c.HiddenTabs.Add(Convs.Party);
        Ok("enter: the current tab when that is hidden too", !w.EnterTo("") && w.View == Convs.Near, w.View);
        c.HiddenTabs.Clear();
        c.EnterOpens[""] = tab.Id;
        c.EnterOpens["Ctrl"] = Convs.Near;
        foreach (var with in new[] { "", "Shift", "Ctrl" })
            c.EnterOpens.Remove(Configuration.Otherwise + with);
        w.Open(Convs.Near);
        Tell("Juno Farrow", DateTime.Now.AddSeconds(-2), true);
        Ok("enter: nor one that only you wrote", With(VirtualKey.SHIFT) && w.View == Convs.Near, w.View);
        Say(XivChatType.TellIncoming, "Hale Winter", "are you coming?");
        Tell("Sela Marsh", DateTime.Now.AddDays(-1));
        var tell = Convs.Tell("Hale Winter", here);
        Frames(3);
        Ok("enter: Shift opens the last tell", With(VirtualKey.SHIFT) && w.View == tell && w.Input.Active, w.View);
        Ok("enter: which it goes to", w.Input.Target is { Chan: Chan.Tell, Name: "Hale Winter" }, w.Input.Target);
        Ok("enter: Ctrl opens another tab", With(VirtualKey.CONTROL) && w.View == Convs.Near && w.Input.Active, w.View);
        Ok("enter: not with both held", !With(VirtualKey.CONTROL, VirtualKey.SHIFT));
        Ok("enter: nor with Alt, which has none", !With(VirtualKey.MENU));
        w.Open(Convs.Near);
        held.UnionWith([VirtualKey.RETURN, VirtualKey.SHIFT]);
        Ok("enter: nothing while typing", !keys.EnterWith(true) && held.Count == 2 && w.View == Convs.Near);
        Ok("enter: nor for a key still held from it", keys.EnterWith(false) && w.View == Convs.Near, w.View);
        held.Clear();

        w.TogglePop(tell);
        Frames(6);
        w.Open(Convs.Near);
        With(VirtualKey.SHIFT);
        Ok("enter: a tell in a popout is typed in there", !w.Input.Active && plugin.Panels.For(tell)!.Input.Active, w.View);
        w.TogglePop(tell);
        Frames(6);

        Leave();
        SettingsPage("Opening and sending", true);
        Shot("113-enter-opens");
        var all = Paint.Letters();
        Ok("enter: in the settings", all.Contains("EnteropensRaidnight") && all.Contains("Shift+EnteropensLasttell"), all);
        var at = LineOf("Raidnight");
        ClickOn(at.X + 8, at.Y + 8);
        Frames(4);
        Shot("113b-enter-choice");
        all = Paint.Letters();
        Ok("enter: any tab that can be typed in", all.Contains("Currenttab") && all.Contains("Party") && all.Contains("Lasttell"), all);
        Inside("Ifnotavailable");
        Shot("113e-enter-otherwise");
        var party = Paint.FindLowest("Party") ?? new Vector2(5, 5);
        ClickOn(party.X + 8, party.Y + 8);
        Frames(4);
        Ok(
            "enter: and one for when it can't be opened",
            c.EnterOpens.GetValueOrDefault(Configuration.Otherwise) == Convs.Party && c.EnterOpens[""] == tab.Id,
            string.Join(", ", c.EnterOpens)
        );
        Ok("enter: which closes the list", !Paint.Letters().Contains("Ifnotavailable"));
        c.EnterOpens.Remove(Configuration.Otherwise);
        Choose("Raidnight");

        void Choose(string what)
        {
            var row = LineOf(what);
            ClickOn(row.X + 8, row.Y + 8);
            Frames(4);
        }

        Choose("Lastwindow");
        Ok(
            "enter: the last window is one of them",
            c.EnterOpens[""] == Configuration.LastWindow && Paint.Letters().Contains("EnteropensLastwindow")
        );
        Choose("Lastwindow");
        Ok("enter: it needs nothing else", !Paint.Letters().Contains("Ifnotavailable"));
        Choose("Raidnight");
        Ok("enter: and not any more with a tab", c.EnterOpens[""] == tab.Id);
        ClickOn(W - 3, 3);
        plugin.Settings.IsOpen = false;
        w.TogglePop(Convs.Company);
        Frames(6);
        c.EnterOpens[""] = Convs.Company;
        c.NoTextBox.Add(Convs.Company);
        Leave();
        w.EnterTo("");
        Frames(4);
        Ok(
            "enter: a popout without a text box is written to from the main window",
            w.Input.Active && w.Input.Target.Chan == Chan.FreeCompany,
            w.Input.Target
        );
        c.NoTextBox.Remove(Convs.Company);
        w.TogglePop(Convs.Company);
        Frames(6);
        c.EnterOpens[""] = tab.Id;

        c.Tabs.Remove(tab);
        plugin.TabsChanged();
        Ok("enter: forgets a tab that is deleted", !c.EnterOpens.ContainsKey("") && c.EnterOpens.Count == 2);

        // The death roll button.
        plugin.Duel.Targeted = () => null;
        plugin.Duel.OpenOrClose();
        Frames(3);
        var open = plugin.Duel.IsOpen;
        Shot("113c-duel-lit");
        plugin.Duel.OpenOrClose();
        Ok("death roll: its button opens and closes it", open && !plugin.Duel.IsOpen);

        // Linkshell names beside their commands.
        var name = Names.LinkshellName;
        Names.LinkshellName = conv => conv == "cw1" ? "Moonlit Teahouse" : "";
        string For(string command) => plugin.Actions.Commands().First(e => e.Name == command).Detail;
        Ok(
            "commands: a linkshell's has its name",
            For("/cwl1") == "Moonlit Teahouse" && For("/cwlinkshell1") == "Moonlit Teahouse",
            For("/cwl1")
        );
        Ok("commands: others are as before", For("/cwl2") == "/cwlinkshell2" && For("/l1") != "Moonlit Teahouse", For("/cwl2"));
        w.Open(Convs.Near);
        w.Focus(null, "");
        Frames(4);
        Type("/cwl");
        Frames(3);
        Shot("113d-linkshell-names");
        Ok("commands: and it is in the list", Paint.Letters().Contains("MoonlitTeahouse"), Paint.Letters());
        Clear();
        var company = Names.CompanyName;
        Names.CompanyName = () => "Copper Kettle";
        string Beside(Chan chan)
        {
            w.Open(chan == Chan.FreeCompany ? Convs.Company : "cw1");
            w.Input.SetTarget(new Target(chan, 1));
            Frames(4);
            ImGui.GetIO().AddMousePosEvent(5, 5);
            Frames(3);
            return Paint.Letters().Replace("\n", " ");
        }

        var shell = Beside(Chan.CrossLinkshell);
        Shot("113e-linkshell-button");
        Ok(
            "channel button: a linkshell's name, and which one it is",
            shell.Contains("MoonlitTeahouse") && shell.Contains("MessageCW1"),
            shell
        );
        var fc = Beside(Chan.FreeCompany);
        Shot("113f-company-button");
        Ok("channel button: the free company's name", fc.Contains("CopperKettle"), fc);
        Ok(
            "company name: also what its tab is called",
            Names.Of(Convs.Company) == "Copper Kettle" && w.TabTip(Convs.Company).Contains("Copper Kettle"),
            w.TabTip(Convs.Company)
        );
        Ok("company name: the text box keeps its own setting", fc.Contains("MessageFreeCompany"), fc);
        plugin.Config.CompanyOnTab = false;
        Ok("company name: or as before", Names.Of(Convs.Company) == "Free Company" && Beside(Chan.FreeCompany).Contains("CopperKettle"));
        plugin.Config.CompanyOnTab = true;
        plugin.Config.CompanyOnButton = false;
        Ok("channel button: linkshells have their own switch", Beside(Chan.CrossLinkshell).Contains("MoonlitTeahouse"));
        Ok(
            "channel button: or as short as before",
            Beside(Chan.FreeCompany) is var off && !off.Contains("CopperKettle") && off.Contains("FC"),
            off
        );
        plugin.Config.CompanyInBox = true;
        Ok("message text: linkshells have their own switch", Beside(Chan.CrossLinkshell).Contains("MessageCW1"));
        Ok(
            "message text: a name of its own",
            Beside(Chan.FreeCompany) is var hint && hint.Contains("MessageCopperKettle") && hint.Contains("FC"),
            hint
        );
        (plugin.Config.CompanyOnButton, plugin.Config.ShellInBox) = (true, true);
        shell = Beside(Chan.CrossLinkshell);
        Shot("113g-both-names");
        Ok("message text: both at once", shell.Contains("MessageMoonlitTeahouse") && !shell.Contains("CW1"), shell);
        plugin.HideNames(true);
        Ok("company name: not while names are hidden", Names.Of(Convs.Company) == "Free Company");
        Ok("message text: not while names are hidden", !Beside(Chan.CrossLinkshell).Contains("MessageMoonlitTeahouse"));
        plugin.HideNames(false);
        (plugin.Config.CompanyInBox, plugin.Config.ShellInBox) = (false, false);
        plugin.Settings.IsOpen = true;
        Frames(3);
        SettingsPage("Text box", true);
        ImGui.GetIO().AddMousePosEvent(500, 400);
        Frames(2);
        ImGui.GetIO().AddMouseWheelEvent(0, -4);
        Frames(4);
        Shot("113h-name-switches");
        plugin.Settings.IsOpen = false;
        Frames(3);
        plugin.HideNames(true);
        Ok("channel button: not while names are hidden", !Beside(Chan.CrossLinkshell).Contains("MoonlitTeahouse"));
        Ok("channel button: nor the company's", !Beside(Chan.FreeCompany).Contains("CopperKettle"));
        plugin.HideNames(false);
        Names.CompanyName = company;
        w.Open(Convs.Near);
        plugin.HideNames(true);
        Ok("commands: not while names are hidden", For("/cwl1") == "/cwlinkshell1", For("/cwl1"));
        plugin.HideNames(false);
        Names.LinkshellName = name;

        Leave();
        Say(XivChatType.TellIncoming, "Hale Winter", "good night");
        Ok("enter: a tell before Murmur was loaded again counts", store.LastTell(plugin.LoggedInAt!.Value) == tell);
        void Log(bool on)
        {
            loggedOut = !on;
            typeof(Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
            Frames(3);
        }

        Log(false);
        Ok("enter: logged out", plugin.LoggedInAt is null && !w.EnterTo("Shift"));
        Log(true);
        Ok(
            "enter: a new session starts without one",
            plugin.LoggedInAt is { } at2 && DateTime.Now - at2 < TimeSpan.FromMinutes(1) && !w.EnterTo("Shift"),
            plugin.LoggedInAt
        );
        c.EnterOpens.Clear();
        c.TakeKeys = took;
        state.SetValue(null, before);
        store.Clear();
        w.Open(Convs.Home);
        plugin.Save();
        Frames(3);
    }
}
