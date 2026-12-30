using System.Text;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestCommands()
    {
        const string Boxed = "♥♡";
        var (w, config) = (plugin.Window, plugin.Config);
        List<string> played = [];
        plugin.Commands.Play = lines => played = lines.ConvertAll(Encoding.UTF8.GetString);
        config.Commands.Clear();
        w.Open(Murmur.Core.Convs.Home);
        w.Input.SetTarget(Target.Say);
        Frames(3);

        plugin.Config.ActionsAsText = true;
        plugin.ActionEditor.New();
        Frames(6);
        Type("SayHey!");
        Frames(3);
        Ok(
            "commands: a name keeps only what can be typed",
            config.Commands is [{ Name: "sayhey" }],
            config.Commands.FirstOrDefault()?.Name
        );
        Ok("commands: says when there is nothing in it", Paint.Letters().Contains("Ithasnolinesyet"), Paint.Letters());
        Press(ImGuiKey.Tab);
        Type("hello there");
        Press(ImGuiKey.Enter);
        Type("/wave <t>");
        Frames(3);
        Shot("80-commands");
        var one = config.Commands[0];
        Ok("commands: lines are taken in", one.Lines().SequenceEqual(["hello there", "/wave <t>"]), one.Text);
        var at = Paint.Find("Symbols")!.Value;
        ClickOn(at.X + 6, at.Y + 6);
        Frames(4);
        Shot("80b-symbols");
        Ok(
            "commands: symbols are sorted",
            Paint.Letters() is var page && page.Contains("Heartsandstars") && page.Contains("Linesandarrows"),
            page
        );
        var letters = LineOf("Heartsandstars");
        ClickOn(letters.X + 14, letters.Y + 34);
        ClickOn(letters.X + 14 + MathF.Round(28 * ImGui.GetFontSize() / 17), letters.Y + 34);
        Frames(3);
        Ok("commands: symbols go in at the cursor", one.Text.EndsWith("/wave <t>" + Boxed), one.Text);
        Press(ImGuiKey.Escape);
        Frames(3);
        plugin.ActionEditor.IsOpen = false;
        Frames(3);

        void Enter(string typed)
        {
            w.Input.Focus();
            Frames(4);
            Clear();
            Type(typed);
            Press(ImGuiKey.Escape);
            w.Input.Focus();
            Frames(4);
            Press(ImGuiKey.Enter);
            Frames(3);
        }

        var before = sent.Count;
        Enter("/sayhey");
        Ok("commands: typing it runs it", played.SequenceEqual(["/say hello there", "/wave <t>" + Boxed]), string.Join("|", played));
        Ok(
            "commands: and empties the box, sending nothing else",
            Text() == "" && sent.Count == before,
            Text() + " " + (sent.Count - before)
        );
        played = [];
        plugin.Commands.Locked = () => true;
        Enter("/sayhey");
        Ok("commands: waits for a locked macro", played.Count == 0 && Text() == "/sayhey", Text());
        plugin.Commands.Locked = () => false;
        Clear();

        Ok("commands: suggested while typing", plugin.Actions.Commands().Any(c => c is { Name: "/sayhey", Detail: "Your action" }));
        Ok("commands: works in the channel you're in", plugin.Commands.Run(one, new Target(Chan.Party)) is null);
        Frames(2);
        Ok("commands: so plain lines go there", played is ["/party hello there", _], string.Join("|", played));

        one.Name = "wave";
        Ok("commands: the game's own can't be replaced", plugin.Commands.Problem(one, Target.Say)?.Contains("already belongs") == true);
        Ok("commands: and still does what it did", plugin.Commands.Find("/wave") is null);
        config.Commands.Add(new CustomCommand { Name = "sayhey", Text = "a" });
        one.Name = "sayhey";
        Ok("commands: no two with the same name", plugin.Commands.Problem(one, Target.Say)?.Contains("already have") == true);
        config.Commands.RemoveAt(1);
        var text = one.Text;
        config.Commands.Add(new CustomCommand { Name = "second", Text = "a" });
        one.Text = "ok\n/second";
        Ok(
            "commands: one inside another is said not to work",
            plugin.Commands.Problem(one, Target.Say) == "Line 2: an action can't run another one.",
            plugin.Commands.Problem(one, Target.Say)
        );
        config.Commands.RemoveAt(1);
        foreach (var bad in new[] { "/wait 90", "/wait 0.5", "hi <wait.61>" })
        {
            one.Text = bad;
            Ok(
                "commands: a wait the game can't do: " + bad,
                plugin.Commands.Problem(one, Target.Say) == "Line 1: a wait is 1 to 60 whole seconds."
            );
        }
        one.Text = "/wait 60\n/wait\nhi <wait.3>";
        Ok("commands: waits it can do", plugin.Commands.Problem(one, Target.Say) is null, plugin.Commands.Problem(one, Target.Say));
        one.Text = string.Join('\n', Enumerable.Repeat("a", 16));
        Ok("commands: no more lines than the game takes", plugin.Commands.Problem(one, Target.Say) == "Too many lines: 16 of 15.");
        one.Text = "ok\n" + new string('a', 176);
        Ok(
            "commands: nor longer ones, with the channel counted",
            plugin.Commands.Problem(one, Target.Say) == "Line 2 is too long: 181 of 180.",
            plugin.Commands.Problem(one, Target.Say)
        );
        one.Text = text;

        var picker = (Picker)w.Input.GetType().GetField("picker", Any)!.GetValue(w.Input)!;
        var tab = picker.GetType().GetField("tab", Any)!;
        tab.SetValue(picker, 3);
        picker.Open();
        Frames(8);
        Shot("80c-macros-tab");
        played = [];
        at = LineOf("/sayhey");
        ClickOn(at.X + 6, at.Y + 6);
        Frames(4);
        Ok("commands: a click in the emoji window runs it", played.Count == 2, played.Count);
        picker.Open();
        Frames(8);
        at = LineOf("/sayhey");
        ClickOn(at.X + 6, at.Y + 6, 1);
        Frames(6);
        at = LineOf("Favourite");
        ClickOn(at.X + 6, at.Y + 6);
        Frames(4);
        Shot("80h-kept-action");
        Ok(
            "favourites: an action goes on top",
            config.ActionKept is ["sayhey"] && Paint.Letters() is var seen && seen.IndexOf("Favourites") < seen.IndexOf("Youractions"),
            Paint.Letters()
        );
        TestKeptMacros(picker);
        at = LineOf("/sayhey");
        ClickOn(at.X + 6, at.Y + 6, 1);
        Frames(6);
        at = LineOf("Edit");
        ClickOn(at.X + 6, at.Y + 6);
        Frames(6);
        config.ActionKept.Clear();
        Ok("commands: a right-click edits it", plugin.ActionEditor.IsOpen && Paint.Letters().Contains("2of15lines"), Paint.Letters());
        at = Paint.Find("Delete")!.Value;
        ClickOn(at.X + 6, at.Y + 6);
        Frames(3);
        Shot("80f-delete");
        Ok("commands: deleting asks first", config.Commands.Count == 1 && Paint.Letters().Contains("Reallydelete"));
        at = LineOf("Reallydelete");
        ClickOn(at.X + 6, at.Y + 6);
        Frames(3);
        Ok("commands: then deletes", config.Commands.Count == 0, config.Commands.Count);
        plugin.ActionEditor.IsOpen = false;
        Frames(3);

        TestAdding();
    }

    private void TestKeptMacros(Picker picker)
    {
        var (c, ask) = (plugin.Config, GameActions.AskMacros);
        var tab = picker.GetType().GetField("tab", Any)!;
        GameActions.AskMacros = shared => shared ? [] : [new("Pull timer", 0, false, 4), new("Rest here", 0, false, 7)];
        void Again(int which)
        {
            Press(ImGuiKey.Escape);
            tab.SetValue(picker, which);
            picker.Open();
            Frames(8);
        }

        Again(3);
        var at = LineOf("Resthere");
        ClickOn(at.X + 6, at.Y + 6, 1);
        Frames(4);
        Shot("80i-kept-macro");
        var seen = Paint.Letters();
        Ok("favourites: a game macro too", c.MacroKept.Count == 1 && Count(seen, "Resthere") == 2 && Count(seen, "Pulltimer") == 1, seen);
        c.MacroKept.Clear();
        GameActions.AskMacros = ask;

        Again(2);
        var phrase = plugin.Phrases.Search("").First(p => p.Text == "English language");
        at = LineOf(phrase.Text.Replace(" ", ""));
        ClickOn(at.X + 6, at.Y + 6, 1);
        Frames(4);
        Shot("80j-kept-phrase");
        seen = Paint.Letters();
        Ok("favourites: a phrase", c.PhraseKept.SequenceEqual([phrase.Text]) && seen.Contains("Allphrases"), seen);
        c.PhraseKept.Clear();

        Again(5);
        at = LineOf("Heartsandstars");
        ClickOn(at.X + 14, at.Y + 34, 1);
        Frames(4);
        Shot("80k-kept-symbol");
        Ok("favourites: a symbol", c.SymbolKept is ["♥"] && Count(Paint.Letters(), "♥") == 2, Paint.Letters());
        ClickOn(at.X + 14, at.Y + 34, 1);
        Frames(4);
        Ok("favourites: and not any more", c.SymbolKept.Count == 0 && !Paint.Letters().Contains("Favourites"), Paint.Letters());
        Again(3);
    }

    private void TestAdding()
    {
        var config = plugin.Config;
        List<string> played = [];
        plugin.Commands.Play = lines => played = lines.ConvertAll(Encoding.UTF8.GetString);
        plugin.ActionEditor.New();
        Frames(6);
        Type("party trick");
        var one = config.Commands[^1];

        void Pick(string button, string choice, string search = "")
        {
            var at = Paint.Find(button)!.Value;
            ClickOn(at.X + 6, at.Y + 6);
            Frames(4);
            if (search.Length > 0)
            {
                Type(search);
                Frames(3);
            }
            Shot("81-add-" + button.ToLowerInvariant());
            at = LineOf(choice);
            ClickOn(at.X + 6, at.Y + 8);
            Frames(5);
        }

        Pick("Message", "Party");
        Type("watch this");
        Frames(2);
        Ok("adding: a message goes to its channel, ready to type", one.Text == "/party watch this", one.Text);
        Pick("Wait", "2seconds");
        Ok("adding: a wait gets its own line", one.Text == "/party watch this\n/wait 2", one.Text);
        Pick("Emote", "Wave", "wave");
        Ok("adding: an emote is found by name", one.Text.EndsWith("/wait 2\n/wave"), one.Text);
        Type(" ");
        Pick("Target", "Target<t>");
        Ok("adding: a target goes in at the cursor", one.Text.EndsWith("/wave <t>"), one.Text);
        Pick("Command", "/echo", "echo");
        Ok("adding: other commands are found as well", one.Text.EndsWith("/wave <t>\n/echo "), one.Text);
        Press(ImGuiKey.UpArrow, 4);
        Pick("Wait", "1second");
        Ok("adding: lands below the line the cursor is in", one.Lines()[1] == "/wait 1" && one.Lines().Count == 5, one.Text);
        Shot("81b-added");
        Ok("adding: nothing is wrong with it", plugin.Commands.Problem(one, Target.Say) is null, plugin.Commands.Problem(one, Target.Say));
        Ok("adding: nothing runs before it's asked for", played.Count == 0);
        Ok("adding: and it all reaches the macro player", plugin.Commands.Run(one, Target.Say) is null);
        Frames(2);
        Ok(
            "adding: in order",
            played.SequenceEqual(["/party watch this", "/wait 1", "/wait 2", "/wave <t>", "/echo"]),
            string.Join("|", played)
        );
        config.Commands.Remove(one);
        plugin.Config.ActionsAsText = plugin.ActionEditor.IsOpen = false;
        Frames(3);
    }
}
