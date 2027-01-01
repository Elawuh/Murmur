using Dalamud.Bindings.ImGui;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private readonly List<uint> menuHeard = [];

    // Buttons with something behind an arrow, made in the editor.
    private void TestArrowButtons()
    {
        var (config, editor) = (plugin.Config, plugin.ActionEditor);
        config.Bar.Clear();
        var logs = BarButtons.Add(config.Bar, new BarButton { Line = "/murmur" });
        var after = BarButtons.Add(config.Bar, new BarButton { Line = "good evening" });
        editor.Open(logs);
        Frames(4);
        Shot("arrow0-editor");

        // Which arguments show.
        Choose("Itsarguments");
        Frames(3);
        Shot("arrow1-arguments");
        var known = plugin.Buttons.Known(logs).Select(s => s.Insert.Trim()).ToList();
        Ok(
            "arguments: all of them at first",
            logs.Arguments && known.Count > 3 && known.All(k => BarButtons.Shows(logs, k)),
            string.Join("|", known)
        );
        var tick = Paint.Find("logs");
        Ok("arguments: listed to tick", tick is not null, Paint.Letters());
        if (tick is { } at)
            ClickOn(at.X + 6, at.Y + 7);
        Frames(3);
        Ok(
            "arguments: one can be left out",
            logs.Without is ["logs"] && !BarButtons.Shows(logs, "logs") && BarButtons.Shows(logs, "help"),
            string.Join("|", logs.Without)
        );
        Choose("None");
        Ok("arguments: or all of them", !logs.Arguments && !plugin.Buttons.TakesArguments(logs) && !plugin.Buttons.HasMore(logs));
        Choose("Addyourown,withcommasbetween");
        Type("one thing, two,, two ,three");
        Press(ImGuiKey.Enter);
        Frames(4);
        Shot("arrow2-own-words");
        Ok(
            "arguments: own ones, also several at once",
            logs.Words.SequenceEqual(["one thing", "two", "three"]),
            string.Join("|", logs.Words)
        );
        Ok("arguments: only those are behind the arrow then", plugin.Buttons.HasMore(logs) && known.All(k => !BarButtons.Shows(logs, k)));
        ClickOn(W - 3, 3);
        Frames(3);
        var read = Shared.Read(new Shared { Buttons = [logs] }.Write());
        Ok("arguments: shared with the button", read?.Buttons is [{ Words.Count: 3, Without.Count: > 3 }]);

        // Without help of its own it can still have some.
        var silent = BarButtons.Add(config.Bar, new BarButton { Line = "/nohelpatall" });
        Ok("arguments: none without help", !plugin.Buttons.TakesArguments(silent));
        BarButtons.AddWords(silent, "here");
        Ok("arguments: until some are added", plugin.Buttons.HasMore(silent));
        BarButtons.Remove(config.Bar, silent);

        // One behind the arrow starts with the same command.
        editor.Open(logs);
        Frames(4);
        Choose("Addabutton");
        Frames(3);
        Ok("arrow: a new one starts with its command", logs.Items is [{ Line: "/murmur " }], logs.Items.Count);
        Type("logs");
        Frames(3);
        Shot("arrow3-prefilled");
        Ok("arrow: and typing goes on after that", logs.Items is [{ Line: "/murmur logs" }], logs.Items.FirstOrDefault()?.Line);
        editor.Open(logs);
        Frames(3);
        Choose("Addabutton");
        Frames(3);
        editor.IsOpen = false;
        editor.Leave();
        Frames(4);
        Ok("arrow: one left unfinished goes", logs.Items.Count == 1, logs.Items.Count);

        // What is in it can be hidden in the list.
        editor.Open(logs);
        Frames(4);
        var (corner, _) = editor.Room;
        Ok("list: shows what is in it", Paint.Letters().Contains("/murmurlogs"));
        ClickOn(corner.X + 212 - 10 - 14, corner.Y + 67);
        Frames(4);
        Shot("arrow4-closed");
        Ok("list: until it is closed", logs.Closed && !Paint.Letters().Contains("/murmurlogs"), Paint.Letters());
        editor.Open(logs.Items[0]);
        Frames(4);
        Ok("list: opening one in it shows it again", !logs.Closed && Paint.Letters().Contains("/murmurlogs"));

        // A button turned into a folder.
        editor.Open(after);
        Frames(4);
        Choose("Makeitafolder");
        Frames(3);
        Shot("arrow5-folder");
        Ok(
            "folder: what the button did is the first in it",
            BarButtons.OnlyOpens(after) && after is { Name: "good evening", Icon: not 0, Items: [{ Line: "good evening" }] },
            Newtonsoft.Json.JsonConvert.SerializeObject(after)
        );
        editor.Open(logs);
        Frames(3);
        Choose("Makeitafolder");
        Ok(
            "folder: with its arguments, before what was there",
            logs is { Line: "", Arguments: false, Words.Count: 0, Items: [{ Line: "/murmur", Words.Count: 3 }, { Line: "/murmur logs" }] },
            Newtonsoft.Json.JsonConvert.SerializeObject(logs)
        );
        editor.IsOpen = false;
        config.Bar.Clear();
        Frames(4);
    }

    private void TestMenuSound()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        w.Open(Convs.Near);
        Frames(6);
        Say(Dalamud.Game.Text.XivChatType.Say, "Tam Reed", "soundcheck");
        Frames(6);
        menuHeard.Clear();
        void Right()
        {
            var line = LineOf("soundcheck");
            ClickOn(line.X + 10, line.Y + 8, 1);
            Frames(4);
        }

        void Away()
        {
            ClickOn(W - 3, 3);
            Frames(4);
        }

        Right();
        Ok("menu sound: once when it opens", menuHeard is [Murmur.Game.MenuSound.Opens], string.Join(" ", menuHeard));
        Away();
        Ok("menu sound: and when it closes", menuHeard is [_, Murmur.Game.MenuSound.Closes], string.Join(" ", menuHeard));
        c.MenuSounds = false;
        Right();
        Away();
        Ok("menu sound: can be off", menuHeard.Count == 2, string.Join(" ", menuHeard));
        c.MenuSounds = true;
        ImGui.GetIO().AddMousePosEvent(850, 540);
        Frames(20);
        Ok("menu sound: none by itself", menuHeard.Count == 2, string.Join(" ", menuHeard));

        menuHeard.Clear();
        plugin.Settings.IsOpen = true;
        Frames(4);
        Ok("menu sound: a window opens", menuHeard is [Murmur.Game.MenuSound.Opens], string.Join(" ", menuHeard));
        SettingsPage("Opening and sending", true);
        Frames(6);
        menuHeard.Clear();
        var typing = c.KeepFocus;
        var box = LineOf("Keeptyping");
        ClickOn(box.X + 6, box.Y + 7);
        Frames(4);
        Ok(
            "menu sound: a click on a box to tick",
            c.KeepFocus != typing && menuHeard is [Murmur.Game.MenuSound.Click],
            string.Join(" ", menuHeard)
        );
        c.KeepFocus = typing;
        menuHeard.Clear();
        ClickOn(box.X + 300, box.Y + 7);
        Frames(4);
        Ok("menu sound: none beside it", menuHeard.Count == 0, string.Join(" ", menuHeard));
        plugin.Settings.IsOpen = false;
        Frames(4);
        Ok("menu sound: and closes", menuHeard is [Murmur.Game.MenuSound.Closes], string.Join(" ", menuHeard));

        menuHeard.Clear();
        plugin.Logs.IsOpen = true;
        Frames(6);
        menuHeard.Clear();
        var list = LineOf("Everyone");
        ClickOn(list.X + 6, list.Y + 7);
        Frames(4);
        Ok("menu sound: a list to pick from", menuHeard is [Murmur.Game.MenuSound.Opens], string.Join(" ", menuHeard));
        Away();
        plugin.Logs.IsOpen = false;
        Frames(4);
        menuHeard.Clear();
        ImGui.GetIO().AddMousePosEvent(850, 540);
        Frames(3);
        w.Open(Convs.Party);
        Frames(4);
        Ok("menu sound: not when nothing was clicked", menuHeard.Count == 0, string.Join(" ", menuHeard));
    }
}
