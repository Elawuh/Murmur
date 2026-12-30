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
        ClickOn(button.X + 6, button.Y + 8);
        Frames(3);
        Shot("97c-player-look");
        all = Paint.Letters();
        Ok(
            "player colours: glow, gradient and animated are there",
            all.Contains("Glow") && all.Contains("Gradient") && all.Contains("Backtoautomatic"),
            all
        );
        // The first in the list has only a colour so far.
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
        plugin.Settings.IsOpen = false;
        c.Colours.Clear();
        c.PeopleColours.Clear();
        c.PeopleLooks.Clear();
        plugin.Restyle();
        plugin.Save();
        store.Clear();
        Frames(3);
    }
}
