using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestNameLengths()
    {
        var (w, c, names) = (plugin.Window, plugin.Config, plugin.NameLengths);
        var groups = names.ReadGroups;
        var game = 0u;
        names.Setting = () => game;
        names.ReadGroups = () => ([("Juno Farrow", "Gilgamesh")], [("Sela Marsh", "Gilgamesh")]);
        plugin.Store.Clear();
        w.Open(Convs.Near);
        string See()
        {
            names.Refresh();
            plugin.Save();
            Frames(4);
            return Paint.Letters().Replace("\n", " ");
        }

        foreach (var who in new[] { "Juno Farrow", "Sela Marsh", "Corin Bly" })
            Say(XivChatType.Say, who, "hello");
        Say(XivChatType.StandardEmote, "Corin Bly", "Corin Bly waves to Juno Farrow.");
        Say(XivChatType.NPCDialogue, "Old Merchant", "buy something");
        var seen = See();
        Ok("name length: full unless the game says otherwise", seen.Contains("JunoFarrow") && seen.Contains("CorinBly"), seen);
        game = 1;
        seen = See();
        Ok(
            "name length: short surnames as in the game",
            seen.Contains("JunoF.") && seen.Contains("SelaM.") && !seen.Contains("Farrow"),
            seen
        );
        Ok("name length: also inside an emote", seen.Contains("CorinB.") && !seen.Contains("Bly"), seen);
        game = 2;
        seen = See();
        Ok("name length: short first names", seen.Contains("J.Farrow") && seen.Contains("C.Bly"), seen);
        game = 3;
        seen = See();
        Ok("name length: initials", seen.Contains("J.F.") && seen.Contains("S.M.") && seen.Contains("C.B."), seen);
        c.NameStyles[Relation.Party] = NameStyle.Full;
        c.NameStyles[Relation.Alliance] = NameStyle.Surname;
        seen = See();
        Ok(
            "name length: one for each kind of player",
            seen.Contains("JunoFarrow") && seen.Contains("SelaM.") && seen.Contains("C.B."),
            seen
        );
        plugin.People.Clear();
        c.NameStyles[Relation.Company] = NameStyle.Forename;
        Ok("company: nobody is taken for a member", !plugin.People.IsCompany("Corin Bly", "Gilgamesh"));
        plugin.People.ReadCompany = () => [("Corin Bly", "Gilgamesh")];
        typeof(Murmur.Game.People).GetField("nextCompany", Any)!.SetValue(plugin.People, DateTime.MinValue);
        Ok("company: the game's list says who is one", plugin.People.Refresh() && plugin.People.IsCompany("Corin Bly", "Gilgamesh"));
        seen = See();
        Ok("name length: also for the free company", seen.Contains("C.Bly") && seen.Contains("JunoFarrow"), seen);
        Say(XivChatType.FreeCompany, "Hazel Frost", "hi all");
        Ok("company: so does talking in its chat", plugin.People.IsCompany("Hazel Frost", "Gilgamesh"));
        plugin.People.ReadTag = (name, _) => name == "Corin Bly" ? "Moogl" : "";
        Ok(
            "company: the tag is known for who is near",
            plugin.About("Corin Bly", "Gilgamesh") is { Company: true, Tag: "Moogl" }
                && plugin.About("Juno Farrow", "Gilgamesh") is { Company: false, Tag: "" }
        );
        Shot("93-name-length");
        w.OpenPlayer("Corin Bly", "Gilgamesh");
        Frames(5);
        Ok("company: and shown in the player menu", Paint.Letters().Contains("Moogl"), Paint.Letters());
        Shot("93b-company-menu");
        ImGuiP.ClosePopupToLevel(0, false);
        plugin.Settings.IsOpen = true;
        SettingsPage("Messages");
        Frames(3);
        // The arrow of the list right behind its label.
        var row = LineOf("Namelength");
        ClickOn(row.X + Murmur.UI.Draw.Px(150), row.Y + 8);
        Frames(3);
        Shot("93c-name-length-menu");
        var menu = Paint.Letters();
        Ok(
            "name length: the menu says what each one is",
            menu.Contains("Party:Fullname") && menu.Contains("Everyoneelse:Sameasthegame"),
            menu
        );
        ImGuiP.ClosePopupToLevel(0, false);
        plugin.Settings.IsOpen = false;
        Frames(3);
        names.ReadGroups = () => ([], []);
        seen = See();
        Ok("name length: changes once they leave", seen.Contains("J.F.") && !seen.Contains("Farrow"), seen);
        c.HideNames = true;
        seen = See();
        Ok("name length: nothing of a hidden name shows", !seen.Contains("J.F.") && !seen.Contains("Juno"), seen);
        c.HideNames = false;
        c.NameStyles.Clear();
        plugin.People.ReadCompany = () => [];
        plugin.People.ReadTag = (_, _) => "";
        plugin.People.Clear();
        (game, names.ReadGroups) = (0, groups);
        See();
        plugin.Store.Clear();
        w.Open(Convs.Home);
        Frames(2);
    }
}
