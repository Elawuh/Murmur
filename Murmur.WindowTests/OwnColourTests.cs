using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestOwnColours()
    {
        const string Hale = "Hale Winter";
        var (w, c, store) = (plugin.Window, plugin.Config, plugin.Store);
        store.Clear();
        w.Open(Convs.Home);
        Say(XivChatType.CrossLinkShell1, Hale, "first one");
        Say(XivChatType.CrossLinkShell2, Hale, "second one");
        c.Colours["cw"] = 0xFF00A5FF;
        c.Colours["cw2"] = 0xFFFF80C0;
        plugin.Restyle();
        Frames(4);
        Ok(
            "shell colours: one has its own, the others share theirs",
            plugin.Theme.Colour("cw2") == 0xFFFF80C0 && plugin.Theme.Colour("cw1") == 0xFF00A5FF && plugin.Theme.Colour("cw3") == 0xFF00A5FF
        );
        Shot("97-shell-colours");

        var key = $"{Hale}@{plugin.HomeWorld}";
        c.PeopleLooks[key] = new NameLook { Gradient = true, Glow = true };
        c.PeopleColours[$"Sela Marsh@{plugin.HomeWorld}"] = 0xFFFFC040;
        plugin.Restyle();
        SettingsPage("Colours", true);
        ImGui.GetIO().AddMousePosEvent(300, 300);
        var all = Paint.Letters();
        for (var i = 0; i < 12 && !all.Contains("Yourlinkshells"); i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, -1);
            Frames(2);
            all = Paint.Letters();
        }

        Ok("shell colours: settings list each of them", all.Contains("Yourlinkshells"), all);
        for (var i = 0; i < 12; i++)
        {
            ImGui.GetIO().AddMousePosEvent(620, 300);
            ImGui.GetIO().AddMouseWheelEvent(0, -5);
            Frames(2);
        }

        Shot("97b-player-colours");
        all = Paint.Letters();
        Ok("player colours: with a look only, or a colour only", all.Contains("HaleWinter") && all.Contains("SelaMarsh"), all);
        var button = Paint.Find("Change") ?? default;
        // Beside the second name, as they are sorted.
        ClickOn(button.X + 6, LineOf("SelaMarsh").Y + 8);
        Frames(3);
        Shot("97c-player-look");
        all = Paint.Letters();
        Ok(
            "player colours: glow, gradient and animated are there",
            all.Contains("Glow") && all.Contains("Gradient") && all.Contains("Backtoautomatic"),
            all
        );
        // That one has only a colour so far.
        var glow = Paint.Find("Glow") ?? default;
        ClickOn(glow.X + 4, glow.Y + 8);
        Frames(3);
        Ok(
            "player colours: switching glow on there",
            c.PeopleLooks.TryGetValue($"Sela Marsh@{plugin.HomeWorld}", out var look) && look.Glow,
            string.Join(", ", c.PeopleLooks.Keys)
        );
        Ok("player colours: and then it can move", Paint.Letters().Contains("Animated"));
        var back = Paint.Find("Backto") ?? default;
        ClickOn(back.X + 6, back.Y + 8);
        Frames(3);
        Ok(
            "player colours: back to automatic",
            !c.PeopleLooks.ContainsKey($"Sela Marsh@{plugin.HomeWorld}")
                && !c.PeopleColours.ContainsKey($"Sela Marsh@{plugin.HomeWorld}")
                && c.PeopleLooks.ContainsKey(key)
        );
        ClickOn(W - 3, 3);
        TestFindingPlayers();
        plugin.Settings.IsOpen = false;
        c.Colours.Clear();
        c.PeopleColours.Clear();
        c.PeopleLooks.Clear();
        plugin.Restyle();
        plugin.Save();
        store.Clear();
        Frames(3);
    }

    private void TestFindingPlayers()
    {
        var c = plugin.Config;
        // Or their names are found in the chat behind it.
        plugin.Store.Clear();
        c.PeopleColours.Clear();
        c.PeopleLooks.Clear();
        foreach (
            var (who, colour) in new[]
            {
                ("Tam Reed@Tonberry", 0xFF80C0FFu),
                ("Hale Winter@Kujata", 0xFFFFC040u),
                ("Odile Pemberton@Cactuar", 0xFFC080FFu),
                ("Juno Farrow@Kujata", 0xFF60E0A0u),
                ("Ivy Lockhart@Balmung", 0xFF5050FFu),
            }
        )
            c.PeopleColours[who] = colour;
        plugin.Restyle();

        // The first words of the names, from the top down.
        string Order()
        {
            Frames(4);
            return string.Join(
                " ",
                new[] { "Tam", "Hale", "Odile", "Juno", "Ivy" }
                    .Select(n => (Name: n, At: Paint.Find(n)))
                    .Where(n => n.At is not null)
                    .OrderBy(n => n.At!.Value.Y)
                    .Select(n => n.Name)
            );
        }

        void Is(string what, string wanted) => Ok("player colours: " + what, Order() is var got && got == wanted, got);
        void Scroll()
        {
            ImGui.GetIO().AddMousePosEvent(620, 300);
            for (var i = 0; i < 6; i++)
            {
                ImGui.GetIO().AddMouseWheelEvent(0, -30);
                Frames(2);
            }
        }

        void Click(string what)
        {
            var at = LineOf(what);
            ClickOn(at.X + 6, at.Y + 8);
            Frames(3);
        }

        void Write(string text)
        {
            foreach (var ch in text)
                ImGui.GetIO().AddInputCharacter(ch);
            Frames(3);
        }

        Scroll();
        Is("sorted by name", "Hale Ivy Juno Odile Tam");
        var (one, two) = (LineOf("Balmung"), LineOf("Cactuar"));
        Ok("player colours: the worlds line up", Math.Abs(one.X - two.X) < 1 && two.Y > one.Y, $"{one} {two}");
        Shot("97d-player-list");
        Click("World");
        Is("or by world", "Ivy Odile Hale Juno Tam");
        Click("Findaplayer");
        Write("kuj");
        Is("found by world", "Hale Juno");
        Shot("97e-player-found");
        var box = LineOf("Sortby");
        Write(" far");
        Shot("97f-player-both");
        Is("by both", "Juno");
        Ok("player colours: the page stays where it is meanwhile", LineOf("Sortby") == box, $"{LineOf("Sortby")} {box}");
        Write("zz");
        Ok("player colours: says so when there is nobody", Order() == "" && Paint.Letters().Contains("Nobodyfound"), Paint.Letters());
        Ok("player colours: and still the page stays", LineOf("Sortby") == box, $"{LineOf("Sortby")} {box}");
        plugin.Settings.IsOpen = false;
        Frames(3);
        plugin.Settings.OnOpen();
        SettingsPage("Colours", true);
        Scroll();
        Shot("97g-player-again");
        Is("all there again when it is opened anew", "Ivy Odile Hale Juno Tam");
        plugin.HideNames(true);
        Frames(3);
        Ok("player colours: no worlds while names are hidden", !Paint.Letters().Contains("Balmung"), Paint.Letters());
        plugin.HideNames(false);
        c.PeopleByWorld = false;
    }
}
