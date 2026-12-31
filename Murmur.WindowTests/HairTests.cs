using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestHair()
    {
        var (c, w, hair, home) = (plugin.Config, plugin.Window, plugin.Hair, plugin.HomeWorld);
        var (view, read) = (w.View, hair.Read);
        static uint Rgb(uint c) => 0xFF000000 | ((c & 255) << 16) | (c & 0xFF00) | ((c >> 16) & 255);
        (string Name, uint Main, uint Second)[] all =
        [
            ("Juno Farrow", 0x0c0b0d, 0),
            ("Hale Winter", 0x2b1a12, 0),
            ("Miri Ashdown", 0x101018, 0xd23a8c),
            ("Sela Marsh", 0xf2efe9, 0x6fb7ff),
            ("Corin Bly", 0xd8b36a, 0),
            ("Wren Halloway", 0x8c2417, 0xe08a3c),
            ("Hazel Frost", 0x1b2f66, 0),
            ("Nell Ashby", 0x3a1450, 0x2a0f3c),
        ];
        var here = all.ToList();
        hair.Read = () => here.Select(p => (p.Name, home, new HairLook(Rgb(p.Main), p.Second == 0 ? 0 : Rgb(p.Second)))).ToList();
        void Look()
        {
            if (hair.Refresh(plugin.Store.HasFrom))
                plugin.Restyle();
            Frames(3);
        }

        plugin.Store.Clear();
        plugin.Previews.Drop(_ => true);
        w.Open(Convs.Near);
        foreach (var p in all)
            Say(XivChatType.Say, p.Name, "a night like this");
        Frames(3);
        var t = plugin.Theme;
        void ToTheEnd()
        {
            for (var i = 0; i < 12; i++)
            {
                ImGui.GetIO().AddMousePosEvent(620, 300);
                ImGui.GetIO().AddMouseWheelEvent(0, -5);
                Frames(2);
            }
        }

        const string Corin = "Corin Bly",
            Miri = "Miri Ashdown",
            Juno = "Juno Farrow";
        var usual = t.NameColour(Corin);
        Look();
        Ok("hair: usual name colours at first", Paint.InkOf("CorinBly") == usual);
        c.HairColours = true;
        plugin.Save();
        Frames(3);
        Shot("30g-hair");
        Ok("hair: a name in the colour of the hair", Paint.InkOf("CorinBly") == Rgb(0xd8b36a), $"{Paint.InkOf("CorinBly"):x8}");
        var (dark, two) = (t.NamePaint(Juno), t.NamePaint(Miri));
        Ok("hair: dark hair glows", dark.Glow != 0 && dark.To == 0 && t.NamePaint(Corin).Plain, dark);
        Ok("hair: highlights are a gradient", two.To == HairInk.Of(t, Rgb(0xd23a8c)), two);

        var dim = (
            from th in Theme.All
            from h in all.SelectMany(p => new[] { p.Main, p.Second }).Where(h => h != 0)
            let ink = HairInk.Of(th, Rgb(h))
            where Theme.Contrast(ink, th.Raise) < 4.4
            select $"{th.Name} {h:x6}"
        ).ToList();
        Ok("hair: any can be read in every theme", dim.Count == 0, string.Join(", ", dim));
        var lost = (
            from th in Theme.All
            from h in all.SelectMany(p => new[] { p.Main, p.Second }).Where(h => h != 0)
            from back in new[] { Rgb(h), HairInk.Of(th, Rgb(h)) }
            where Theme.Contrast(th.Over(back), back) < 3
            select $"{th.Name} {h:x6}"
        ).ToList();
        Ok("hair: the letter on a tell's button too", lost.Count == 0, string.Join(", ", lost));

        var seen = Theme.Contrast(t.NamePaint(Juno).Colour, t.Raise);
        c.HairContrast = 80;
        var more = Theme.Contrast(t.NamePaint(Juno).Colour, t.Raise);
        Ok("hair: dark hair is as easy to see as chosen", seen >= 4.4f && more > seen * 1.4f, (seen, more));
        c.HairContrast = 0;
        Ok("hair: or as it is", t.NamePaint(Juno).Plain && t.NamePaint(Juno).Colour == Rgb(0x0c0b0d), t.NamePaint(Juno));
        c.HairContrast = 45;
        plugin.Restyle();
        here.RemoveAll(p => p.Name == Corin);
        Look();
        Ok("hair: it is remembered when they are gone", Paint.InkOf("CorinBly") == Rgb(0xd8b36a) && c.Hair.ContainsKey(Corin));
        here.Add((Corin, 0xffffff, 0));
        Look();
        Ok("hair: a new colour is noticed", Paint.InkOf("CorinBly") == 0xFFFFFFFF, $"{Paint.InkOf("CorinBly"):x8}");
        here.Add(("Ivy Lockhart", 0x40c060, 0));
        Ok(
            "hair: someone silent changes nothing",
            !hair.Refresh(plugin.Store.HasFrom) && !c.Hair.ContainsKey("Ivy Lockhart") && t.NameColour("Ivy Lockhart") == Rgb(0x40c060)
        );
        c.PeopleColours[$"{Corin}@{home}"] = 0xFF2040FF;
        c.PeopleColours[$"{Juno}@{home}"] = 0xFF2040FF;
        plugin.Restyle();
        Frames(3);
        Ok("hair: a picked name colour stays, without the glow", Paint.InkOf("CorinBly") == 0xFF2040FF && t.NamePaint(Juno).Plain);
        SettingsPage("Colours", true);
        ToTheEnd();
        var use = Paint.FindLowest("Usepickedcolours");
        if (use is { } at)
            ClickOn(at.X - 12, at.Y + 6);
        Frames(4);
        Shot("30k-picked-off");
        plugin.Settings.IsOpen = false;
        Frames(3);
        Ok(
            "hair: picked colours can be off, and are kept",
            use is not null
                && !c.UsePeopleColours
                && Paint.InkOf("CorinBly") == 0xFFFFFFFF
                && c.PeopleColours.Count == 2
                && !t.NamePaint(Juno).Plain,
            $"{Paint.InkOf("CorinBly"):x8} {c.PeopleColours.Count}"
        );
        c.UsePeopleColours = true;
        plugin.Restyle();
        Ok("hair: and on again", t.NameColour(Corin) == 0xFF2040FF);
        SettingsPage("Colours", true);
        ToTheEnd();
        var row = Paint.FindLowest("CorinBly") ?? new System.Numerics.Vector2(5, 5);
        ClickOn(row.X - 14, row.Y + 6);
        Frames(4);
        Shot("30l-one-off");
        Ok(
            "hair: or for one person",
            c.PeopleOff is [Corin + "@" + "Gilgamesh"]
                && t.NameColour(Corin) == 0xFFFFFFFF
                && t.NameColour(Juno) == 0xFF2040FF
                && c.PeopleColours.Count == 2,
            string.Join(",", c.PeopleOff)
        );
        ClickOn(row.X - 14, row.Y + 6);
        Frames(4);
        Ok("hair: and back", c.PeopleOff.Count == 0 && t.NameColour(Corin) == 0xFF2040FF);
        plugin.Settings.IsOpen = false;
        Frames(2);
        c.PeopleColours.Remove($"{Corin}@{home}");
        c.PeopleColours.Remove($"{Juno}@{home}");
        c.EveryName.Moves = true;
        plugin.Restyle();
        Ok("hair: moving names still move", t.NamePaint(Miri).Moves);
        c.EveryName.Moves = false;
        plugin.HideNames(true);
        Frames(3);
        Ok("hair: hidden names don't glow", t.NamePaint(Juno).Plain);
        plugin.HideNames(false);

        var theme = c.Theme;
        foreach (var (name, picture) in new[] { ("Paper", "30h-hair-light"), ("Smoke", "30m-hair-smoke"), (theme, "30i-hair-rows") })
        {
            c.Theme = name;
            c.Layout = name == theme ? Layout.Rows : Layout.Blocks;
            plugin.Restyle();
            plugin.Save();
            Frames(4);
            Shot(picture);
        }

        c.Layout = Layout.Blocks;
        c.HairContrast = 0;
        foreach (var p in all.Take(4))
            Say(XivChatType.TellIncoming, p.Name, "hi");
        plugin.Restyle();
        Frames(30);
        Shot("30n-tell-buttons");
        c.HairContrast = 45;
        plugin.Restyle();
        Frames(3);
        Shot("30o-tell-buttons");
        c.HairContrast = 45;
        plugin.Restyle();
        SettingsPage("Colours", true);
        Shot("30j-hair-settings");
        plugin.Settings.IsOpen = false;
        for (var i = 0; i < 450; i++)
            here.Add(($"Someone {i}", 0x40c060, 0));
        hair.Refresh((_, _) => true);
        here.Clear();
        hair.Refresh((_, _) => true);
        Ok("hair: only so many are remembered", c.Hair.Count == 400, c.Hair.Count);
        hair.Read = () => throw new InvalidOperationException("test");
        Ok("hair: a failure changes nothing", !hair.Refresh((_, _) => true));
        hair.Read = read;
        hair.Clear();
        c.Hair.Clear();
        c.HairColours = false;
        plugin.Store.Clear();
        plugin.Save();
        w.Open(view);
        Frames(3);
    }
}
