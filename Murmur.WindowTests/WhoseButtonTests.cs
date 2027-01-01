using Dalamud.Bindings.ImGui;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    // Buttons that are only for some of the player's characters.
    private void TestWhoseButtons()
    {
        var (config, editor) = (plugin.Config, plugin.ActionEditor);
        config.Bar.Clear();
        var me = plugin.PlayerName;
        var menu = BarButtons.Add(config.Bar, new BarButton { Name = "Looks", Folder = true });
        var mine = BarButtons.Add(config.Bar, new BarButton { Name = "Blue coat", Line = "one" }, menu);
        var theirs = BarButtons.Add(
            config.Bar,
            new BarButton
            {
                Name = "Red coat",
                Line = "two",
                For = ["Odile Pemberton"],
            },
            menu
        );
        var both = BarButtons.Add(config.Bar, new BarButton { Name = "Hat", Line = "three" }, menu);

        editor.Open(mine);
        Frames(4);
        Shot("whose0-editor");
        Ok("whose: everyone's at first", mine.For.Count == 0 && BarButtons.IsFor(mine, "Odile Pemberton"));
        Choose(me.Replace(" ", ""));
        Frames(3);
        Shot("whose1-picked");
        Ok("whose: for one character", mine.For.SequenceEqual([me]), string.Join("|", mine.For));
        Ok("whose: others it was told about are offered", Paint.Letters().Contains("OdilePemberton"), Paint.Letters());
        Choose("All");
        Ok("whose: and back to all", mine.For.Count == 0);
        mine.For.Add(me);

        List<string> Shown(List<BarButton> of) => [.. plugin.Buttons.Showing(of).Select(b => b.Name)];
        Ok(
            "whose: others' are in a folder at the end",
            Shown(menu.Items).SequenceEqual(["Blue coat", "Hat", "Other characters"]),
            string.Join("|", Shown(menu.Items))
        );
        Ok("whose: which holds them", Shown(plugin.Buttons.Showing(menu.Items)[^1].Items).SequenceEqual(["Red coat"]));
        editor.Open(mine);
        Frames(4);
        Choose("Hideothercharacters");
        Ok(
            "whose: or are left out",
            config.HideOthersButtons && Shown(menu.Items).SequenceEqual(["Blue coat", "Hat"]),
            string.Join("|", Shown(menu.Items))
        );
        config.HideOthersButtons = false;
        editor.IsOpen = false;
        editor.Leave();

        // On the bar itself, and what that looks like.
        plugin.Window.Open(Convs.Near);
        BarButtons.Put(config.Bar, theirs, null);
        Frames(4);
        Ok(
            "whose: the same on the bar",
            Shown(config.Bar).SequenceEqual(["Looks", "Other characters"]),
            string.Join("|", Shown(config.Bar))
        );
        Shot("whose2-bar");
        BarButtons.Put(config.Bar, theirs, menu);
        Ok("whose: a folder with only others' shows them", BarButtons.Showing([theirs], me, false) is [{ Name: "Red coat" }]);
        Ok("whose: before a login all of them are there", BarButtons.Showing(menu.Items, "", true).Count == 3);
        var read = Shared.Read(new Shared { Buttons = [menu] }.Write());
        Ok(
            "whose: names aren't shared",
            read is not null && BarButtons.All(read.Buttons).All(b => b.For.Count == 0) && both.For.Count == 0
        );
        config.Bar.Clear();
        Frames(4);
    }
}
