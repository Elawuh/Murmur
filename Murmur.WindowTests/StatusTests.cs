using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Lumina.Excel.Sheets;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // Busy, away and in group pose: in the list of who is online, around you, and on names in chat.
    private void TestStatus()
    {
        var (c, side, here) = (plugin.Config, plugin.Side, plugin.HomeWorld);
        var rows = Svc.Data.GetExcelSheet<OnlineStatus>();
        string Name(int row) => rows.GetRow((uint)row).Name.ExtractText();
        Ok(
            "status: the game's own numbers",
            (Name(Online.BusyRow), Name(Online.AwayRow), Name(Online.PosingRow), Name(Online.OnlineRow))
                == ("Busy", "Away from Keyboard", "Camera Mode", "Online")
        );
        var order = new[] { Online.BusyRow, Online.AwayRow, Online.PosingRow, Online.OnlineRow };
        Ok(
            "status: in the game's order",
            order.Select(r => rows.GetRow((uint)r).Priority).SequenceEqual(order.Select(r => rows.GetRow((uint)r).Priority).Order())
        );
        const ulong On = 1ul << Online.OnlineRow;
        Ok(
            "status: each from its bit, the first of several",
            Online.FromState(On | (1ul << 12)) == Presence.Busy
                && Online.FromState(On | (1ul << 18)) == Presence.Posing
                && Online.FromState(On | (1ul << 17) | (1ul << 18)) == Presence.Away
                && Online.FromState(On | (1ul << 12) | (1ul << 17)) == Presence.Busy
                && Online.FromState(On | (1ul << 22)) == Presence.Online
        );
        Ok(
            "status: and from what someone shows",
            new uint[] { 12, 17, 18, 47, 0, 22 }
                .Select(Online.FromRow)
                .SequenceEqual([Presence.Busy, Presence.Away, Presence.Posing, Presence.Online, Presence.Online, Presence.Online])
        );

        // The list of friends.
        var r = plugin.Roster;
        var was = (r.Find, r.Ready, r.Ask, r.Read, r.Complete, plugin.Neighbours.Read, plugin.People.ReadAway, c.SideWidth);
        (string Name, Presence Is)[] people =
        [
            ("Hale Winter", Presence.Busy),
            ("Juno Farrow", Presence.Away),
            ("Miri Ashdown", Presence.Posing),
            ("Sela Marsh", Presence.Online),
        ];
        (r.Find, r.Ready, r.Ask, r.Complete) = (() => [], _ => true, _ => true, _ => null);
        var settles = Roster.Settles;
        Roster.Settles = TimeSpan.FromSeconds(0.1);
        r.Read = _ => people.Select(p => new RosterList.Entry(p.Name, here, p.Is, "Mist")).ToList();
        r.Clear();
        c.OnlineOpen = [Roster.Friends];
        side.Show("");
        plugin.Window.Open(Convs.Home);
        side.Show(SidePanel.Online);
        for (var i = 0; i < 60 && r.Of(Roster.Friends) is null; i++)
        {
            Frames(2);
            Thread.Sleep(40);
        }
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(4);
        Shot("99s-status-friends");
        Ok("status: all of them count as online", r.Number(Roster.Friends) == "4", r.Number(Roster.Friends));
        foreach (var (name, now) in people)
        {
            Ok($"status: {now} in friends", Marked(name, now, true));
            Ok($"status: {now} said when pointing", !StatusLook.Has(now) || Tip(name).Contains(StatusLook.Called(now).Replace(" ", "")));
        }

        // Around you.
        plugin.Neighbours.Read = () => people.Select((p, i) => new Neighbours.Person(p.Name, here, 3 + i, p.Is));
        Thread.Sleep(1100);
        side.Show(SidePanel.Zone);
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(4);
        Shot("99s-status-around");
        foreach (var (name, now) in people)
        {
            Ok($"status: {now} around you", Marked(name, now, false));
            Ok($"status: {now} said there too", !StatusLook.Has(now) || Tip(name).Contains(StatusLook.Called(now).Replace(" ", "")));
        }
        side.Show("");

        // On names in chat.
        List<(string, string)> away = [("Juno Farrow", here)];
        plugin.Store.Clear();
        plugin.People.Clear();
        plugin.People.ReadAway = () => away;
        Say(XivChatType.Say, "Juno Farrow", "back in five");
        Say(XivChatType.Say, "Sela Marsh", "take your time");
        plugin.Window.Open(Convs.Near);
        plugin.People.Refresh();
        plugin.Restyle();
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(8);
        Shot("99s-status-names");
        Ok("status: zzz on who is away", InChat() > 0 && plugin.People.IsAway("Juno Farrow", here));
        Ok("status: nothing changes while that stays", !Later());
        c.AwayIcon = false;
        plugin.Restyle();
        Frames(4);
        Ok("status: not when it's off", InChat() == 0);
        c.AwayIcon = true;
        away = [("Juno Farrow", here), ("Corin Bly", here)];
        Ok("status: nor for someone who said nothing", !Later((n, _) => n != "Corin Bly"));
        away = [];
        Ok("status: gone once they're back", Later() && !plugin.People.IsAway("Juno Farrow", here));
        plugin.Restyle();
        Frames(4);
        Ok("status: also in chat", InChat() == 0);

        (r.Find, r.Ready, r.Ask, r.Read, r.Complete, plugin.Neighbours.Read, plugin.People.ReadAway, c.SideWidth) = was;
        Roster.Settles = settles;
        r.Clear();
        plugin.Store.Clear();
        plugin.People.Clear();
        plugin.Window.Open(Convs.Home);
        Frames(3);

        bool Later(Func<string, string, bool>? matters = null)
        {
            typeof(People).GetField("nextAway", Any)!.SetValue(plugin.People, default(DateTime));
            return plugin.People.Refresh(matters);
        }

        int InChat() => Drawn(plugin.Theme.Away, new Vector2(0, 0), new Vector2(W, H));

        bool Marked(string name, Presence now, bool before)
        {
            var at = Paint.Find(name.Split(' ')[0])!.Value;
            var (from, to) = before
                ? (new Vector2(at.X - Draw.Px(24), at.Y - 2), new Vector2(at.X - 1, at.Y + Draw.Px(18)))
                : (new Vector2(at.X + Draw.Px(30), at.Y - 2), new Vector2(at.X + c.SideWidth, at.Y + Draw.Px(18)));
            Presence[] all = [Presence.Away, Presence.Busy, Presence.Posing];
            return all.All(p => Drawn(StatusLook.Colour(p, plugin.Theme), from, to) > 0 == (p == now));
        }

        string Tip(string name)
        {
            var at = Paint.Find(name.Split(' ')[0])!.Value;
            ImGui.GetIO().AddMousePosEvent(at.X + 6, at.Y + 6);
            Frames(20);
            var said = Paint.Letters();
            ImGui.GetIO().AddMousePosEvent(5, 5);
            Frames(4);
            return said;
        }

        // How many corners of that colour there are in a part of the screen, however see-through.
        int Drawn(uint colour, Vector2 from, Vector2 to)
        {
            var (data, n) = (ImGui.GetDrawData(), 0);
            for (var i = 0; i < data.CmdListsCount; i++)
            {
                var v = new ImDrawListPtr(data.CmdLists[i]).VtxBuffer;
                for (var k = 0; k < v.Size; k++)
                {
                    var p = v[k];
                    if (
                        ((p.Col ^ colour) & 0xFFFFFF) == 0
                        && p.Col >> 24 > 0
                        && p.Pos.X >= from.X
                        && p.Pos.X <= to.X
                        && p.Pos.Y >= from.Y
                        && p.Pos.Y <= to.Y
                    )
                        n++;
                }
            }

            return n;
        }
    }
}
