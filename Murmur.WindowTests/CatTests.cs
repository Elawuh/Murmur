using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Text;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestCats()
    {
        var (c, w) = (plugin.Config, plugin.Window);
        var (submit, key) = (plugin.Outbox.Submit, c.KeepFocus);
        var gone = new List<string>();
        plugin.Outbox.Submit = b => gone.Add(System.Text.Encoding.UTF8.GetString(b));
        string? Say(string text)
        {
            gone.Clear();
            w.Input.SetText(text, text.Length);
            Frames(2);
            w.Input.Send();
            Frames(3);
            return gone.LastOrDefault();
        }

        plugin.Settings.IsOpen = false;
        FillChat();
        SetSize(new System.Numerics.Vector2(20, 20), new System.Numerics.Vector2(480, 420));
        w.Open(Convs.Near);
        w.Input.SetTarget(Target.Say);
        w.Input.SetText("", 0);
        ImGui.GetIO().AddMousePosEvent(800, 20);
        (c.CatsFound, c.CatMode) = (false, CatMode.Nyan);
        Frames(4);
        Ok("cats: nothing before the cat has been by", Say("I need a nap") == "/say I need a nap", string.Join("|", gone));
        Ok("cats: nor its commands", Say("/nyan no") == "/nyan no", string.Join("|", gone));
        c.CatMode = CatMode.Off;
        SettingsPage("Text box", true);
        Ok("cats: nor the setting", !Paint.Letters().Contains("Catmode"), Paint.Letters());
        plugin.Settings.IsOpen = false;
        Frames(3);

        ChatInput.Strolls = true;
        bool Out() => Paint.Letters().Contains("^.^");
        var waited = 0;
        Frames(300);
        Ok("cats: none while nobody types", !Out());
        void Type()
        {
            w.Input.Focus();
            Frames(3);
            ImGui.GetIO().AddInputCharacter('a');
            Frames(3);
        }

        Type();
        while (!Out() && waited++ < 900)
            Frames(1);
        Ok("cats: one comes out", Out() && waited is > 60 and < 200, waited);
        w.Input.SetText("", 0);
        var highs = new List<float>();
        for (var i = 0; i < 150; i++)
        {
            Frames(1);
            if ((Paint.Find("^.^") ?? Paint.Find("^o^")) is { } peek)
                highs.Add(peek.Y);
            if (i is 50 or 100 or 120)
                Shot($"cat-peeks-{i}");
        }

        Ok(
            "cats: peeks, ducks and hops out",
            highs.Count > 100 && highs.Max() - highs.Min() > 10,
            $"{highs.Count} {highs.Min()} {highs.Max()}"
        );
        Frames(100);
        Shot("cat-walks");
        var at = Paint.Find("^.^");
        Frames(40);
        Ok(
            "cats: walks",
            at is { } a && Paint.Find("^.^") is { } b && b.X > a.X + 5 && Math.Abs(b.Y - a.Y) < 1,
            $"{at} {Paint.Find("^.^")}"
        );
        var spot = Paint.Find("^.^") ?? new System.Numerics.Vector2(5, 5);
        ImGui.GetIO().AddMousePosEvent(spot.X + 6, spot.Y + 6);
        Frames(3);
        var (still, face) = (Paint.Find("^o^"), Paint.Letters().Contains("^o^"));
        Frames(30);
        Ok("cats: waits for the mouse", face && still == Paint.Find("^o^"), $"{still} {Paint.Find("^o^")}");
        ClickOn(spot.X + 6, spot.Y + 6);
        ImGui.GetIO().AddMousePosEvent(800, 20);
        Frames(3);
        Ok("cats: caught", c.CatsFound && !Out() && Paint.Letters().Contains("Nya!"), Paint.Letters());
        Shot("cat-caught");
        var button = Paint.Find("Cat settings") ?? Paint.Find("Catsettings") ?? new System.Numerics.Vector2(5, 5);
        ClickOn(button.X + 4, button.Y + 5);
        Frames(8);
        Ok("cats: its button opens the setting", plugin.Settings.IsOpen && Paint.Letters().Contains("Catmode"), Paint.Letters());
        Ok("cats: and then it's done", !Paint.Letters().Contains("Nya!"), Paint.Letters());
        Shot("cat-jump");
        ImGui.GetIO().AddMousePosEvent(800, 20);
        plugin.Settings.IsOpen = false;
        Frames(3);

        Ok("cats: doesn't come back then", c.CatCaught && c.CatWalks == 0, c.CatWalks);

        // Nobody caught it. Someone who has been here since the time it only came once has just this set.
        (c.CatsFound, c.CatCaught) = (true, false);
        foreach (var time in new[] { 1, 2, 3 })
        {
            w.Input.Reset();
            Type();
            var left = 0;
            while (c.CatWalks < time && left++ < 4000)
                Frames(1);
            Ok($"cats: goes home by itself, {time}", c.CatWalks == time && left > 300, left);
            Type();
            Frames(150);
            Ok($"cats: and stays there until the next login, {time}", !Out());
        }

        w.Input.Reset();
        Type();
        Frames(300);
        Ok("cats: not forever", !Out() && c.CatWalks == 3, c.CatWalks);
        w.Input.Reset();
        Frames(3);

        c.CatStays = true;
        string[] faces = ["^.^", "^-^", "-.-", "^q^", "^o^", "o.o", "^w^"];
        System.Numerics.Vector2? Cat() => faces.Select(face => Paint.Find(face)).FirstOrDefault(p => p is not null);
        var came = new List<float>();
        for (var i = 0; i < 200; i++)
        {
            Frames(1);
            if (Cat() is { } one)
                came.Add(one.Y);
        }

        Ok("cats: also hops out when it stays", came.Count > 120 && came.Max() - came.Min() > 10, came.Count);
        Ok("cats: one that stays", Cat() is not null, Paint.Letters());
        var (lost, seen, shown) = (0, new HashSet<int>(), new HashSet<string>());
        frameTime = 0.1f;
        for (var i = 0; i < 3000; i++)
        {
            Frames(1);
            if (Cat() is not { } here)
            {
                lost++;
                continue;
            }

            seen.Add((int)here.X / 20);
            foreach (
                var (what, name) in new[]
                {
                    ("zz", "naps"),
                    ("^q^", "washes"),
                    ("^o^=/", "paws"),
                    ("<:3", "chases"),
                    ("===^-^", "stretches"),
                }
            )
                if (Paint.Find(what) is { X: > 90, Y: > 300 } && shown.Add(name))
                    Shot("cat-" + name);
        }

        frameTime = 1 / 60f;
        // A hunt is rare, so here is a cat that has just begun one.
        var hunter = new PetCat(new Random(3));
        while (hunter.Doing != PetCat.Act.Chase)
            hunter.Step(0.05f, 360, 34, false);
        var field = typeof(ChatInput).GetField("pet", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        field.SetValue(w.Input, hunter);
        Frames(14);
        Ok(
            "cats: hunts a mouse",
            Paint.Find("<:3") is { } prey && Cat() is { } cat && prey.X < cat.X && Math.Abs(prey.Y - cat.Y) < 8,
            Paint.Letters()
        );
        Shot("cat-chases");
        Frames(240);
        Ok("cats: that gets away", Paint.Find("<:3") is null && Cat() is not null, Paint.Letters());
        Shot("cat-lost");
        Ok("cats: never out of sight", lost == 0, lost);
        Ok("cats: all over the box", seen.Count > 10 && shown.Count >= 2, $"{seen.Count} {string.Join(" ", shown)}");
        Say("no");
        Ok("cats: likes it when you write", Paint.Letters().Contains("♥"), Paint.Letters());
        Shot("cat-likes");
        if (Cat() is { } pat)
        {
            ImGui.GetIO().AddMousePosEvent(pat.X + 4, pat.Y + 6);
            Frames(220);
            Ok("cats: purrs", Paint.Letters().Contains("purr"), Paint.Letters());
            Shot("cat-purrs");
            var (liked, spoke) = (false, false);
            for (var i = 0; i < 40 && !(liked && spoke); i++)
            {
                ClickOn(pat.X + 4, pat.Y + 6);
                var all = Paint.Letters();
                Ok("cats: no settings for one that stays", !all.Contains("Catsettings") && !all.Contains("Nya!"), all);
                liked |= all.Contains("♥");
                if (!spoke && (all.Contains("nya~") || all.Contains("mrrp") || all.Contains("mew")))
                {
                    spoke = true;
                    Shot("cat-says");
                }
            }

            Ok("cats: a click is only nice", liked && spoke, $"{liked} {spoke}");
            ImGui.GetIO().AddMousePosEvent(800, 20);
        }

        c.CatStays = false;
        Frames(3);
        Ok("cats: or sent away", Cat() is null);
        ChatInput.Strolls = false;

        // Each font is a button, and only one of them is lit.
        var (smooth, comic) = (c.SmoothFont, c.ComicSans);
        SettingsPage("Theme", true);
        Ok("fonts: three to pick from", Paint.Letters().Contains("DalamudNotoSansComicSans"), Paint.Letters());
        foreach (var (name, want) in new[] { ("Comic Sans", (true, true)), ("Noto Sans", (true, false)), ("Dalamud", (false, false)) })
        {
            var font = Paint.FindLowest(name.Replace(" ", "")) ?? Paint.FindLowest(name) ?? new System.Numerics.Vector2(5, 5);
            ClickOn(font.X + 4, font.Y + 6);
            Ok("fonts: picked " + name, (c.SmoothFont, c.ComicSans) == want, (c.SmoothFont, c.ComicSans));
        }

        (c.SmoothFont, c.ComicSans) = (smooth, comic);
        plugin.RebuildFont();
        plugin.Settings.IsOpen = false;
        Frames(3);

        Ok("cats: off to begin with", Say("I need a nap") == "/say I need a nap", string.Join("|", gone));
        Ok("cats: one message", Say("/nyan I need a nap") == "/say I nyeed a nyap, nya~", string.Join("|", gone));
        Ok("cats: with a channel", Say("/nyan /p no") == "/p nyo, nya~" || gone[^1] == "/party nyo, nya~", string.Join("|", gone));
        Ok("cats: nothing to say", Say("/meow") == "/say Meow~", string.Join("|", gone));
        Ok("cats: a command is left alone", Say("/nyan /sit no") == "/sit no", string.Join("|", gone));
        w.Input.SetText("/nyan no", 8);
        Frames(3);
        Ok("cats: seen before it is sent", Paint.Letters().Contains("nyo,nya~"), Paint.Letters());
        Shot("cat-preview");

        w.Input.SetText("", 0);
        SettingsPage("Text box", true);
        Ok("cats: a setting now", Paint.Letters().Contains("Catmode"), Paint.Letters());
        Shot("cat-setting");
        var nyan = Paint.FindLowest("Nyan") ?? new System.Numerics.Vector2(5, 5);
        ClickOn(nyan.X + 4, nyan.Y + 6);
        Ok("cats: turned on", c.CatMode == CatMode.Nyan, c.CatMode);
        plugin.Settings.IsOpen = false;
        Frames(3);
        Ok("cats: left on", Say("I need a nap") == "/say I nyeed a nyap, nya~", string.Join("|", gone));
        Ok(
            "cats: another sound for one",
            Say("/meow no") is { } said && said.StartsWith("/say ") && !said.Contains("no"),
            string.Join("|", gone)
        );
        Ok("cats: not in commands", Say("/sit no") == "/sit no", string.Join("|", gone));
        var long1 = string.Concat(Enumerable.Repeat("I need a nap now and then ", 30)).Trim();
        var first = Say(long1);
        var rest = w.Input.Text;
        w.Input.Send();
        Frames(3);
        Ok(
            "cats: a long one is turned once",
            first!.Length <= 500 && rest.Contains("nyeed") && !gone[^1].Contains("nyy") && gone[^1].Split("nya~").Length == 2,
            string.Join("|", gone)
        );
        w.Input.SetText("no", 2);
        Frames(3);
        Shot("cat-on");
        w.Input.SetText("", 0);
        (c.CatMode, c.CatsFound, c.CatCaught, c.CatWalks, c.KeepFocus, plugin.Outbox.Submit) = (CatMode.Off, false, false, 0, key, submit);
        Frames(3);
    }
}
