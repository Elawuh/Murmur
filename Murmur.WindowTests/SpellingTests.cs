using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Text;

public sealed unsafe partial class WindowTests
{
    private void TestSpelling()
    {
        var (w, config, io) = (plugin.Window, plugin.Config, ImGui.GetIO());
        var input = w.Input;
        void Settle(double s = 0.15)
        {
            for (var until = DateTime.Now.AddSeconds(s); DateTime.Now < until; )
                Frames(1);
        }
        List<string> Marked() => plugin.Spelling.Find(input.Text).Select(x => x.Text).ToList();
        void Right(string letters, float dx = 8)
        {
            var at = LineOf(letters);
            ClickOn(at.X + dx, at.Y + 9, 1);
            Settle();
        }
        void Pick(string letters)
        {
            var at = LineOf(letters);
            ClickOn(at.X + 8, at.Y + 9);
            Frames(4);
        }

        for (var i = 0; i < 400 && plugin.Spelling.Language.Length == 0; i++)
            Thread.Sleep(5);
        var knownField = typeof(Spelling).GetField("known", Any)!;
        for (var i = 0; i < 1000 && ((HashSet<string>)knownField.GetValue(plugin.Spelling)!).Count == 0; i++)
            Thread.Sleep(5);
        var known = (HashSet<string>)knownField.GetValue(plugin.Spelling)!;
        Ok(
            "the game's own words are known",
            new[] { "lalafell", "kujata", "limsa", "lominsa", "chocobo", "allagan" }.All(known.Contains),
            known.Count
                + " words, not "
                + string.Join(",", new[] { "lalafell", "kujata", "limsa", "lominsa", "chocobo", "allagan" }.Where(x => !known.Contains(x)))
        );
        var masked = new[]
        {
            "recieve",
            "teh",
            "definately",
            "seperate",
            "wierd",
            "tommorow",
            "untill",
            "becuase",
            "thier",
            "freind",
            "adress",
            "alot",
            "wich",
            "beleive",
            "occured",
        }
            .Where(known.Contains)
            .ToList();
        Ok("and hide no common typos", masked.Count == 0, string.Join(",", masked));

        w.Open(Convs.Near);
        w.Focus(null, "");
        Frames(3);
        Clear();
        Type("did you recieve teh");
        Settle();
        Ok("both typos are found", Marked().SequenceEqual(["recieve", "teh"]), string.Join(",", Marked()));
        Shot("50-spelling-typing");
        Settle(1.1);
        Shot("50b-spelling");
        Right("recieve");
        Shot("50c-suggestions");
        Ok(
            "the menu leaves the word in sight",
            LineOf("receive").Y < LineOf("recieve").Y && LineOf("Add\"recieve\"").Y < LineOf("Say").Y,
            $"{LineOf("receive")} {LineOf("recieve")} {LineOf("Add\"recieve\"")}"
        );
        Pick("receive");
        Ok("one click puts it right", input.Text == "did you receive teh", input.Text);
        Ok("and typing goes on after that word", input.Active);
        Type("X");
        Ok("right there", input.Text == "did you receiveX teh", input.Text);
        Press(ImGuiKey.Backspace);
        Frames(2);
        for (var i = 0; i < 6 && !input.Text.Contains("recieve"); i++)
        {
            Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Z);
            Frames(2);
        }
        Ok("undo brings the old word back", input.Text.Contains("recieve"), input.Text);

        Clear();
        Type("my lalafell saw Juno Farrow. wierd");
        Settle(1.2);
        Tickle();
        Settle(0.1);
        Ok("game words and names are left alone", Marked().SequenceEqual(["wierd"]), string.Join(",", Marked()));
        Right("wierd");
        Ok("no suggestions says so", Letters2().Contains("Nosuggestions"));
        Pick("Add\"wierd\"");
        Settle();
        Ok(
            "a word can be added",
            config.OwnWords.SequenceEqual(["wierd"]) && Marked().Count == 0 && input.Text.EndsWith("wierd"),
            string.Join(",", config.OwnWords)
        );

        Clear();
        input.SetText("/echo recieve", 13);
        Settle();
        Ok("commands are not checked", Marked().Count == 0);

        Clear();
        input.SetText(
            "this is a longer line that wraps around at least once or even twice before we get to recieve and then goes on for a bit so that it has to scroll at the end of it all with teh rest",
            5
        );
        w.Focus(null, "");
        Settle(1.3);
        Shot("51-spelling-wrapped");
        Right("recieve");
        Ok("the right word on a wrapped line", Letters2().Contains("relieve"));
        Pick("receive");
        Ok("is changed in its place", input.Text.Contains("get to receive and"), input.Text);

        Clear();
        input.SetText("we definately recieve mail", 26);
        plugin.Compose.Open();
        Settle(1.3);
        Shot("52-spelling-big");
        Right("recieve");
        Pick("receive");
        Settle();
        Ok(
            "the big box does it too",
            input.Text == "we definately receive mail" && plugin.Compose.Active,
            input.Text + " " + plugin.Compose.Active
        );
        Type("!");
        Ok("and goes on there", input.Text == "we definately receive! mail", input.Text);
        plugin.Compose.IsOpen = false;
        plugin.Compose.OnClose();
        Frames(4);
        Clear();

        plugin.Settings.IsOpen = true;
        Frames(4);
        SettingsPage("Spelling");
        Shot("53-spelling-settings");
        plugin.Settings.IsOpen = false;
        Frames(2);
        plugin.Spelling.Use("de-DE");
        Settle();
        Ok("another language", plugin.Spelling.Language == "de-DE", plugin.Spelling.Language);
        config.Spelling = false;
        input.SetText("teh end", 7);
        Settle(1.2);
        Right("teh");
        Ok("off is off", !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel));
        config.Spelling = true;
        Clear();

        void Tickle()
        {
            typeof(Murmur.Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
            Frames(1);
        }
        string Letters2()
        {
            Frames(2);
            return Paint.Letters();
        }
    }
}
