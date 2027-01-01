using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestNicknames()
    {
        const string Juno = "Juno Farrow",
            Corin = "Corin Bly",
            Sela = "Sela Marsh";
        var (w, c, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        string See()
        {
            Frames(4);
            return Paint.Letters().Replace("\n", " ");
        }

        void Click(string what)
        {
            var at = LineOf(what);
            ClickOn(at.X + 6, at.Y + 8);
            Frames(4);
        }

        void Enter()
        {
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, true);
            Frames(2);
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, false);
            Frames(3);
        }

        plugin.Store.Clear();
        c.Nicknames.Clear();
        plugin.Nicknames.Changed();
        w.Open(Convs.Near);
        Say(XivChatType.Say, Juno, "a night like this");
        Say(XivChatType.Say, Corin, "is made for tea");
        Say(XivChatType.StandardEmote, Corin, "Corin Bly waves to Juno Farrow.");
        w.OpenPlayer(Juno, here);
        Frames(5);
        Click("Nickname");
        Paste("Bee");
        Shot("98-nickname-menu");
        Enter();
        Ok("nicknames: set from the player menu", c.Nicknames.GetValueOrDefault(Alts.Key(Juno, here)) == "Bee", c.Nicknames.Count);
        ImGuiP.ClosePopupToLevel(0, false);
        var seen = See();
        Shot("98b-nickname-chat");
        Ok("nicknames: shown in place of the name", seen.Contains("Bee") && !seen.Contains("Farrow") && seen.Contains("CorinBly"), seen);
        Ok("nicknames: also inside an emote", seen.Contains("wavestoBee."), seen);
        Ok("nicknames: the message keeps the real one", plugin.Store.Get(Convs.Near)[0].Name == Juno);
        c.NameWithNickname = true;
        plugin.Restyle();
        seen = See();
        Shot("98c-nickname-both");
        Ok("nicknames: or both", seen.Contains("Bee(JunoFarrow)") && seen.Contains("wavestoBee(JunoFarrow)."), seen);
        c.NameWithNickname = false;
        c.HideNames = true;
        plugin.Save();
        seen = See();
        Ok("nicknames: nothing shows of one while names are hidden", !seen.Contains("Bee") && !seen.Contains("Juno"), seen);
        c.HideNames = false;
        plugin.Save();

        Say(XivChatType.TellIncoming, Juno, "are you there?");
        var tell = Convs.Tell(Juno, here);
        w.Open(tell);
        seen = See();
        Shot("98d-nickname-tell");
        Ok("nicknames: on their tell", Names.Of(tell) == "Bee" && seen.Contains("MessageBee") && !seen.Contains("Juno"), seen);
        Ok("nicknames: their name is in the tooltip", w.TabTip(tell).StartsWith("Bee (Juno Farrow)"), w.TabTip(tell));
        w.Open(Convs.Near);
        w.OpenPlayer(Juno, here);
        seen = See();
        Shot("98e-nickname-card");
        Ok("nicknames: the menu says both", seen.Contains("JunoFarrow") && seen.Contains("Nickname:Bee"), seen);
        ImGuiP.ClosePopupToLevel(0, false);
        Frames(2);
        w.Input.SetText("/t be", 5);
        Ok(
            "nicknames: found when you type one",
            w.Input.Offer("/t be").Items is [{ Label: Juno } one, ..] && one.Detail.StartsWith("Bee"),
            w.Input.Offer("/t be").Items.Count
        );
        w.Input.SetText("", 0);

        var elsewhere = here == "Excalibur" ? "Gilgamesh" : "Excalibur";
        Ok("nicknames: someone else with that name has none", plugin.Nicknames.Of(Juno, elsewhere) == "");
        w.Search.Start("bee");
        Frames(4);
        seen = Paint.Letters().Replace("\n", " ");
        Shot("98g-nickname-search");
        Ok(
            "nicknames: found in the chat",
            seen.Contains("anightlikethis") && seen.Contains("wavesto") && !seen.Contains("madefortea"),
            seen
        );
        w.Search.Close();
        Frames(3);
        var logs = plugin.Logs;
        void Ready()
        {
            Frames(2);
            for (var i = 0; i < 400 && logs.Reading; i++)
            {
                Frames(1);
                Thread.Sleep(2);
            }

            Frames(3);
        }

        logs.IsOpen = true;
        Ready();
        typeof(LogWindow).GetField("words", Any)!.SetValue(logs, "bee");
        logs.Reload();
        Ready();
        seen = Paint.Letters().Replace("\n", " ");
        Shot("98h-nickname-logs");
        Ok(
            "nicknames: found in the logs",
            logs.Shown.Messages is { Count: >= 3 } lines
                && lines.TrueForAll(m =>
                    m.Name == Juno || m.Text.Contains(Juno) || (m.Name + m.Text).Contains("bee", StringComparison.OrdinalIgnoreCase)
                )
                && lines.Exists(m => m.Text.Contains("waves to"))
                && !lines.Exists(m => m.Text == "is made for tea"),
            logs.Shown.Messages.Count
        );
        typeof(LogWindow).GetField("words", Any)!.SetValue(logs, "");
        logs.Reload();
        Ready();
        string Opened()
        {
            Click("Openastext");
            return File.ReadAllText(links[^1]);
        }

        var plain = Opened();
        c.NicknamesInText = true;
        var named = Opened();
        c.NicknamesInText = false;
        Ok("nicknames: not in the text file", plain.Contains($"{Juno}@") && !plain.Contains("Bee ("));
        Ok("nicknames: or there too", named.Contains($"Bee ({Juno}@{here}): a night like this"));
        logs.IsOpen = false;
        Frames(3);
        plugin.Alts.Link((Sela, here), (Juno, here));
        Say(XivChatType.Say, Sela, "me too");
        seen = See();
        Ok("nicknames: on alts as well", !c.AltNames || seen.Contains("SelaMarsh(Bee)"), seen);
        plugin.Alts.Unlink(Alts.Key(Sela, here));

        plugin.SetNickname(Corin, here, "  Tea\u0007 \uE03C friend with a really long nickname ");
        var tidy = plugin.Nicknames.Of(Corin, here);
        Ok(
            "nicknames: tidied and not too long",
            tidy.StartsWith("Tea") && tidy.Length <= Nicknames.Longest && !tidy.Any(char.IsControl),
            tidy
        );
        plugin.Settings.IsOpen = true;
        SettingsPage("Nicknames", true);
        for (var i = 0; i < 16 && !Paint.Letters().Contains("CorinBly,"); i++)
        {
            ImGui.GetIO().AddMousePosEvent(620, 300);
            ImGui.GetIO().AddMouseWheelEvent(0, -1);
            Frames(2);
        }
        for (var i = 0; i < 3; i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, -1);
            Frames(2);
        }

        seen = See();
        Shot("98f-nickname-list");
        Ok("nicknames: listed in the settings", seen.Contains("JunoFarrow,") && seen.Contains("CorinBly,"), seen);
        SettingsPage("History");
        Shot("98i-nickname-text");
        Ok("nicknames: the text file's setting is with the logs", Paint.Letters().Contains("Nicknamesin"));
        SettingsPage("Tabs");
        ImGui.GetIO().AddMousePosEvent(620, 300);
        ImGui.GetIO().AddMouseWheelEvent(0, 60);
        Frames(3);
        for (var i = 0; i < 20 && !Paint.Letters().Contains("ownname"); i++)
        {
            ImGui.GetIO().AddMousePosEvent(620, 300);
            ImGui.GetIO().AddMouseWheelEvent(0, -1);
            Frames(2);
        }

        Shot("98j-company-name");
        Ok("company name: has a setting", Paint.Letters().Contains("ownname"));
        plugin.Settings.IsOpen = false;
        plugin.SetNickname(Juno, here, "");
        plugin.SetNickname(Corin, here, "");
        seen = See();
        Ok("nicknames: gone again", c.Nicknames.Count == 0 && seen.Contains("JunoFarrow"), seen);
        plugin.Store.Clear();
        w.Open(Convs.Home);
        Frames(2);
    }
}
