using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestSidePopouts()
    {
        const string Juno = "Juno Farrow",
            Sela = "Sela Marsh",
            Hale = "Hale Winter",
            Miri = "Miri Ashdown";
        var here = plugin.HomeWorld;
        var (w, c, side, panels) = (plugin.Window, plugin.Config, plugin.Side, plugin.Panels);
        plugin.Store.Clear();
        c.Popouts.Clear();
        plugin.SyncPopouts();
        side.Show("");
        w.Open(Convs.Home);
        c.Watchers = c.ZoneTab = true;
        var (readNear, readWatch, clock) = (plugin.Neighbours.Read, plugin.Watchers.Read, plugin.Watchers.Clock);
        var (time, looking) = (DateTime.Now, new List<(string, string)>());
        plugin.Watchers.Clock = () => time;
        plugin.Watchers.Read = _ => looking;
        plugin.Neighbours.Read = () => [new(Juno, here, 8.7f), new(Sela, here, 2.2f), new(Hale, here, 31)];
        Thread.Sleep(1100);
        Frames(4);
        string See()
        {
            Frames(3);
            return Paint.Letters();
        }
        void Drag(Vector2 from, Vector2 to)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 10; i++)
            {
                var at = Vector2.Lerp(from, to, i / 10f);
                io.AddMousePosEvent(at.X, at.Y);
                Frames(2);
            }
            io.AddMouseButtonEvent(0, false);
            Frames(5);
        }

        PanelWindow Of(string conv) => (PanelWindow)typeof(Panels).GetMethod("WindowOf", Any)!.Invoke(panels, [conv])!;
        var strip = side.Drawn;
        // The eye comes first, then the people.
        Drag(strip.At + new Vector2(12, 60), new Vector2(560, 300));
        Ok("side popout: dragging a side tab out makes a window", c.Popouts is [Convs.Around], string.Join(",", c.Popouts));
        var pop = Of(Convs.Around);
        ImGui.SetWindowPos("Murmur###MurmurPop" + pop.Dock.Id, new Vector2(520, 120));
        Frames(3);
        Shot("90-side-popout");
        var page = See();
        Ok("side popout: it has the list", page.Contains("SelaMarsh") && page.Contains("3playersaroundyou"), page);
        Ok("side popout: and its tab is gone", side.Drawn.Size.Y < strip.Size.Y - 20, (strip.Size, side.Drawn.Size));
        Ok("side popout: no text box", !panels.All[Convs.Around].Typing);
        w.TogglePop(Convs.Looking);
        Frames(4);
        Ok("side popout: with both out nothing is left at the side", !side.DrawConditions());
        looking = [(Juno, here)];
        time = time.AddSeconds(1);
        Frames(3);
        Ok("side popout: who looks is listed there", See().Contains("1lookingatyou"), Paint.Letters());
        Ok("side popout: no bubble while the list is there", plugin.WatchPopup.Who.Count == 0);
        Of(Convs.Looking).Minimise();
        Frames(6);
        looking = [(Juno, here), (Miri, here)];
        time = time.AddSeconds(1);
        Frames(3);
        Thread.Sleep(250);
        Frames(3);
        Shot("90-side-small");
        Ok("side popout: minimised, a bubble says who", plugin.WatchPopup.Who is [{ Name: Miri }], plugin.WatchPopup.Who.Count);
        side.Show(SidePanel.Looking);
        Frames(6);
        Ok("side popout: opening it brings it back", !Of(Convs.Looking).Dock.Small);

        w.TogglePop(Convs.Looking);
        Frames(4);
        Ok("side popout: closing one puts the tab back", side.DrawConditions() && !c.Popouts.Contains(Convs.Looking));
        strip = side.Drawn;
        ImGui.SetWindowPos("Murmur###MurmurPop" + pop.Dock.Id, new Vector2(620, 160));
        Frames(3);
        Drag(pop.At + new Vector2(40, 12), strip.At + new Vector2(14, 26));
        Ok(
            "side popout: dropped on the side tabs it goes back",
            c.Popouts.Count == 0 && side.Tab == SidePanel.Zone,
            (c.Popouts.Count, side.Tab)
        );

        c.Popouts.AddRange([Convs.Around, Convs.Party]);
        plugin.SyncPopouts();
        Frames(3);
        Docks.Drop(c.Docks, c.Docks[1], c.Docks[0].Root, DockSide.Middle);
        plugin.SyncPopouts();
        Frames(4);
        Ok("side popout: shares a window with a chat", c.Docks.Count == 1 && c.Docks[0].Tabs().Count() == 2, c.Docks.Count);
        c.ZoneTab = false;
        Frames(3);
        Ok("side popout: gone with the tab switched off", !See().Contains("playersaroundyou") && panels.For(Convs.Around) is null);
        c.ZoneTab = true;
        c.Popouts.Clear();
        plugin.SyncPopouts();
        side.Show("");
        (plugin.Neighbours.Read, plugin.Watchers.Read, plugin.Watchers.Clock) = (readNear, readWatch, clock);
        ImGui.GetIO().AddMousePosEvent(800, 20);
        Frames(4);
    }

    private void TestMeant()
    {
        var w = plugin.Window;
        w.Open(Convs.Home);
        var was = ChatInput.NameFor;
        ChatInput.NameFor = s =>
            s switch
            {
                "<t>" => "Juno Farrow",
                "<me>" => plugin.PlayerName,
                _ => "",
            };
        string See()
        {
            Frames(3);
            return Paint.Letters();
        }

        w.Input.SetTarget(Target.Say);
        w.Input.SetText("look at <t> ", 12);
        w.Input.Focus();
        var page = See();
        Shot("91-meant");
        Ok("placeholders: who it is, above the box", page.Contains("<t>JunoFarrow"), page);
        w.Input.SetText("/pat <f> ", 9);
        Ok("placeholders: and when it is nobody", See().Contains("<f>nobody"), Paint.Letters());
        w.Input.SetText("hp is <hp> and 1 < 2 > 1 ", 25);
        Ok("placeholders: only for people", !See().Contains("nobody"), Paint.Letters());
        w.Input.SetText("look at <t", 10);
        Frames(3);
        Shot("91-meant-list");
        Ok(
            "placeholders: the list says it too",
            See().Contains("JunoFarrow·Currenttarget") || Paint.Letters().Contains("JunoFarrow"),
            Paint.Letters()
        );
        plugin.Config.ShowMeant = false;
        w.Input.SetText("look at <t> ", 12);
        Ok("placeholders: can be turned off", !See().Contains("<t>Juno"), Paint.Letters());
        plugin.Config.ShowMeant = true;
        w.Input.SetText("", 0);
        ChatInput.NameFor = was;
        Frames(3);
    }
}
