using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Murmur;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestTranslations()
    {
        const string Juno = "Juno Farrow",
            Sela = "Sela Marsh",
            Me = "Wren Halloway";
        var (w, c, store) = (plugin.Window, plugin.Config, plugin.Store);
        var on = ((Fake)(object)Svc.Interface).On;
        var before = on["get_InstalledPlugins"];
        var all = new[]
        {
            Installed("Babel", "Babel", "1.0.0.0"),
            Installed("Quillwork", "Quillwork", "1.0.0.0"),
            Installed("CherryPie", "Cherry Pie", "1.0.0.0"),
            Installed("SkinCensorSync", "Skin Censor Sync", "1.0.0.0"),
        };
        on["get_InstalledPlugins"] = _ => all;
        plugin.PluginTags.GetType().GetField("read", Any)!.SetValue(plugin.PluginTags, default(DateTime));
        store.Clear();
        w.Open(Convs.Home);
        var home = plugin.HomeWorld;

        // The way Babel writes them.
        void Babel(string rest) =>
            Say(
                XivChatType.Echo,
                "",
                new SeStringBuilder().AddUiForeground(35).AddText("[Babel] ").AddText(rest).AddUiForegroundOff().Build()
            );
        bool In(string conv, string text) => store.Get(conv).Any(m => m.Text.EndsWith(text, StringComparison.Ordinal));

        foreach (
            var (type, tag, conv) in new[]
            {
                (XivChatType.Say, "Say", Convs.Near),
                (XivChatType.Yell, "Yell", Convs.Near),
                (XivChatType.Shout, "Shout", Convs.Near),
                (XivChatType.CustomEmote, "Emote", Convs.Near),
                (XivChatType.Party, "Party", Convs.Party),
                (XivChatType.CrossParty, "Party", Convs.Party),
                (XivChatType.Alliance, "Alliance", Convs.Party),
                (XivChatType.FreeCompany, "FC", Convs.Company),
                (XivChatType.NoviceNetwork, "NN", Convs.Novice),
                (XivChatType.PvPTeam, "PvP", Convs.Pvp),
                (XivChatType.Ls1, "LS1", "ls1"),
                (XivChatType.Ls8, "LS8", "ls8"),
                (XivChatType.CrossLinkShell1, "CWLS1", "cw1"),
                (XivChatType.CrossLinkShell8, "CWLS8", "cw8"),
                (XivChatType.TellIncoming, "Tell", Convs.Tell(Juno, home)),
            }
        )
        {
            Say(type, Juno, "bonjour " + type);
            Babel($"[{tag}] {Juno}@{home}: hello {type}");
            var last = store.Get(conv)[^1];
            Ok(
                $"translations: {type} goes where it was said",
                last.Text.EndsWith("hello " + type, StringComparison.Ordinal) && last.Type == type && !In(Convs.Alerts, "hello " + type),
                last.Text
            );
        }

        Say(XivChatType.TellOutgoing, Sela, "bonsoir");
        Babel($"[Tell>] {Sela}@{home}: good evening");
        Ok("translations: your own tell", In(Convs.Tell(Sela, home), "good evening"));

        Say(XivChatType.FreeCompany, Sela, "salut");
        Say(XivChatType.FreeCompany, Sela, "ça va?");
        Babel($"[FC] {Sela}@{home}: hi (salut)");
        var both = store.Get(Convs.Company)[^1];
        Ok("translations: with the original behind it, that says which one", both is { Of.Text: "salut", Said: "hi" }, both.Said);
        Babel($"{Sela}: hi there: you two");
        Ok("translations: without channel and world", In(Convs.Company, "hi there: you two"));
        Babel($"[FC] Hale Winter@{home}: not seen before");
        Ok("translations: of someone who said nothing stays in Alerts", In(Convs.Alerts, "not seen before"));
        Say(XivChatType.Echo, "", "[Babel] Auto-translate enabled.");
        Ok("translations: Babel's own words stay in Alerts", In(Convs.Alerts, "enabled."));
        Say(XivChatType.Echo, "", $"[Quillwork] [FC] {Sela}@{home}: a page");
        Ok("translations: another plugin's stay in Alerts", In(Convs.Alerts, "a page"));

        // A macro is a line that says so, and then one for each of its lines.
        void Lines(string who, params string[] lines)
        {
            Babel(who + " (macro):");
            foreach (var l in lines)
                Say(XivChatType.Echo, "", new SeStringBuilder().AddUiForeground(35).AddText("  " + l).AddUiForegroundOff().Build());
        }
        foreach (var l in new[] { "tours au nord", "soigneurs au sud", "bonne chance" })
            Say(XivChatType.Alliance, Juno, l);
        var alerts = store.Get(Convs.Alerts).Count;
        Lines($"[Alliance] {Juno}@{home}", "tanks north", "healers south", "good luck");
        Frames(4);
        var macro = store.Get(Convs.Party)[^1];
        Ok(
            "translations: a macro is one, under the last line of it",
            macro is { Said: "tanks north\nhealers south\ngood luck", Of.Text: "bonne chance" } && store.Get(Convs.Alerts).Count == alerts,
            macro.Said
        );
        w.Open(Convs.Party);
        Frames(6);
        Shot("m3-macro");
        var (north, south) = (Paint.Find("tanksnorth") ?? default, Paint.Find("healerssouth") ?? default);
        Ok("translations: with its lines below each other", south.Y - north.Y > 8 && Math.Abs(south.X - north.X) < 24, $"{north} {south}");
        Lines($"[Alliance] {Juno}@{home}", "one more", "and another");
        Say(XivChatType.Alliance, Sela, "d'accord");
        var after = store.Get(Convs.Party).TakeLast(2).Select(m => m.Said).ToList();
        Ok(
            "translations: a macro comes before what is said next",
            after is ["one more\nand another", "d'accord"],
            string.Join(" / ", after)
        );
        Lines($"[FC] Hale Winter@{home}", "nobody said", "any of this");
        Frames(4);
        Ok(
            "translations: a macro of someone who said nothing",
            store.Get(Convs.Alerts)[^1].Text.ReplaceLineEndings("\n").EndsWith("nobody said\nany of this")
        );
        Say(XivChatType.Echo, "", "  two spaces");
        Ok("translations: other lines with spaces are left alone", store.Get(Convs.Alerts)[^1].Text.Trim() == "two spaces");

        w.Open(Convs.Near);
        Frames(3);
        Say(XivChatType.Party, Sela, "merci");
        var unread = store.Unread(Convs.Party);
        Babel($"[Party] {Sela}@{home}: thank you");
        Ok("translations: not one more unread", store.Unread(Convs.Party) == unread && unread > 0, store.Unread(Convs.Party));
        Say(XivChatType.Party, Me, "à demain");
        Babel($"[Party] {Me}: see you tomorrow");
        Say(XivChatType.Party, Sela, "oui");
        w.Open(Convs.Party);
        Frames(6);
        Shot("m3-translations");
        var text = Paint.Letters();
        var (said, below, next) = (Paint.Find("merci") ?? default, Paint.Find("thankyou") ?? default, Paint.Find("demain") ?? default);
        Ok(
            "translations: in the block, right below what was said",
            below.Y > said.Y && below.Y < next.Y && below.Y - said.Y < 24,
            $"{said} {below} {next}"
        );
        Ok(
            "translations: without the name again, or brackets",
            !text.Contains("SelaMarshthankyou") && !text.Contains("[Party]") && !text.Contains("[Babel]"),
            text
        );
        Ok(
            "translations: in your own block too",
            (Paint.Find("seeyou") ?? default).X > 150 && (Paint.Find("seeyou") ?? default).Y > next.Y,
            text
        );
        Ok("translations: softer", Paint.InkOf("thankyou") != Paint.InkOf("merci"));
        var icon = LineOf("thankyou");
        ImGui.GetIO().AddMousePosEvent(below.X - 9, below.Y + 5);
        Frames(4);
        Shot("m3b-translated-tip");
        Ok("translations: the icon says who did it", Paint.Letters().Contains("TranslatedbyBabel"), $"{below} {icon}");
        Ok("translations: and doesn't look like a button", ImGui.GetMouseCursor() != ImGuiMouseCursor.Hand, ImGui.GetMouseCursor());
        var sender = Paint.Find("SelaMarsh")!.Value;
        ImGui.GetIO().AddMousePosEvent(sender.X + 9, sender.Y + 7);
        Frames(4);
        Shot("m3b2-name-hover");
        Ok("translations: a name still does", ImGui.GetMouseCursor() == ImGuiMouseCursor.Hand, ImGui.GetMouseCursor());
        ImGui.GetIO().AddMousePosEvent(860, 20);
        Frames(3);

        // The chat is read again when something about it changes.
        plugin.Restyle();
        Frames(4);
        below = Paint.Find("thankyou") ?? default;
        Ok("translations: still there when it's made anew", below.Y > said.Y && below.Y < (Paint.Find("demain") ?? default).Y, below);
        foreach (var layout in new[] { Layout.Rows, Layout.Blocks })
        {
            c.Layout = layout;
            plugin.Restyle();
            Frames(4);
            if (layout == Layout.Rows)
                Shot("m3c-translated-rows");
            var (a, b) = (Paint.Find("merci") ?? default, Paint.Find("thankyou") ?? default);
            Ok($"translations: below it in {layout}", b.Y > a.Y && b.Y - a.Y < 24, $"{a} {b}");
        }

        plugin.Mute(Sela, home, null);
        Frames(4);
        Ok("translations: gone with a muted player", !Paint.Letters().Contains("thankyou"), Paint.Letters());
        plugin.Unmute(Sela, home);
        Frames(4);
        c.HideNames = true;
        plugin.Save();
        Frames(4);
        text = Paint.Letters();
        Ok("translations: hidden names are hidden there too", text.Contains("thankyou") && !text.Contains("SelaMarsh"), text);
        c.HideNames = false;

        c.Translations = false;
        plugin.Save();
        Babel($"[Party] {Sela}@{home}: and thanks again");
        Ok("translations: can be turned off", In(Convs.Alerts, "and thanks again") && !In(Convs.Party, "and thanks again"));
        c.Translations = true;
        var tab = new CustomTab
        {
            Id = "tab:99",
            Name = "Babel",
            From = [Kind.FromPlugin + "Babel"],
        };
        c.Tabs.Add(tab);
        store.SetTabs(c.Tabs);
        Babel($"[Party] {Sela}@{home}: once more");
        Ok("translations: Babel's own tab gets them", In(tab.Id, "once more") && !In(Convs.Party, "once more"));
        c.Tabs.Remove(tab);
        store.SetTabs(c.Tabs);

        // Coloured names, and what another plugin coloured in chat after everyone else had it.
        store.Clear();
        w.Open(Convs.Alerts);
        Say(
            XivChatType.Debug,
            "",
            new SeStringBuilder().AddText("[Quillwork] ").AddUiForeground("Your page", 500).AddText(" is ready").Build()
        );
        Say(
            XivChatType.Debug,
            "",
            new SeString(new Dalamud.Game.Text.SeStringHandling.Payloads.RawPayload([2, 0x13, 6, 0xFE, 0xFF, 0xFF, 0x20, 0x40, 3]))
                .Append("lantern")
                .Append(new SeString(new Dalamud.Game.Text.SeStringHandling.Payloads.RawPayload([2, 0x13, 2, 0xEC, 3])))
        );
        Frames(6);
        float Vivid(string letters)
        {
            var i = Paint.InkOf(letters);
            var (r, g, b) = (i & 255, (i >> 8) & 255, (i >> 16) & 255);
            return (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b))) / 255f;
        }

        var (page, name, lamp) = (Vivid("Yourpage"), Vivid("Quillwork"), Vivid("lantern"));
        Ok("strength: colours are there at first", page > 0.2f && name > 0.1f && lamp > 0.5f, $"{page} {name} {lamp}");
        Shot("m4-strength-full");
        var (was, wasLamp, wasName, plain) = (
            Paint.InkOf("Yourpage"),
            Paint.InkOf("lantern"),
            Paint.InkOf("Quillwork"),
            Paint.InkOf("isready")
        );
        bool Like(uint a, uint b) =>
            Enumerable.Range(0, 3).All(n => Math.Abs((int)((a >> (n * 8)) & 255) - (int)((b >> (n * 8)) & 255)) < 6);
        c.AlertStrength = 50;
        plugin.Restyle();
        Frames(4);
        Ok(
            "strength: half of it in alerts",
            Like(Paint.InkOf("Yourpage"), Theme.Mix(plain, was, 0.5f))
                && Like(Paint.InkOf("lantern"), Theme.Mix(plain, wasLamp, 0.5f))
                && Like(Paint.InkOf("Quillwork"), Theme.Mix(plain, wasName, 0.5f)),
            $"{Paint.InkOf("Yourpage"):x} {Paint.InkOf("lantern"):x} {Vivid("Quillwork")}"
        );
        c.AlertStrength = 0;
        plugin.Restyle();
        Frames(4);
        Ok(
            "strength: like the rest of the text at 0",
            Like(Paint.InkOf("Yourpage"), plain) && Like(Paint.InkOf("lantern"), plain) && plain != was
        );

        w.Open(Convs.Near);
        Say(XivChatType.Say, Juno, "hello");
        c.PeopleColours[$"{Juno}@{home}"] = 0xFF2040FF;
        plugin.Restyle();
        Frames(6);
        var (textRows, textBlocks) = (c.RowColours, c.BlockColours);
        var full = Vivid("JunoFarrow");
        Ok("strength: names have their own", full > 0.8f, full);
        var talk = plugin.Theme.Ink;
        c.NameStrength = 40;
        plugin.Restyle();
        Frames(4);
        Shot("m5-strength-names");
        Ok(
            "strength: less of a name's colour",
            Like(Paint.InkOf("JunoFarrow"), Theme.Mix(talk, 0xFF2040FF, 0.4f)),
            $"{Paint.InkOf("JunoFarrow"):x}"
        );
        Ok("strength: the picked colour stays as it was", plugin.Theme.FullColour(Juno) == 0xFF2040FF);
        c.PeopleLooks[$"{Juno}@{home}"] = new NameLook
        {
            Gradient = true,
            Glow = true,
            To = 0xFF20FF40,
            GlowColour = 0xFFFF2040,
        };
        plugin.Restyle();
        var paint = plugin.Theme.NamePaint(Juno);
        Ok(
            "strength: gradient and glow too",
            paint.To == Theme.Mix(talk, 0xFF20FF40, 0.4f) && paint.Glow == Theme.Mix(talk, 0xFFFF2040, 0.4f) && !paint.Plain
        );
        c.NameStrength = 0;
        plugin.Restyle();
        Frames(4);
        Ok(
            "strength: at 0 a name is like the text after it",
            Like(Paint.InkOf("JunoFarrow"), Paint.InkOf("hello")) && plugin.Theme.NamePaint(Juno).Plain,
            $"{Paint.InkOf("JunoFarrow"):x} {Paint.InkOf("hello"):x}"
        );
        foreach (var rows in new[] { true, false })
        {
            (c.Layout, c.RowColours, c.BlockColours) = (rows ? Layout.Rows : Layout.Blocks, true, true);
            w.Open(Convs.Company);
            Say(XivChatType.FreeCompany, Juno, "coloured");
            plugin.Restyle();
            Frames(4);
            var (a, b) = (Paint.InkOf("JunoFarrow"), Paint.InkOf("coloured"));
            Ok($"strength: also when text has the chat's colour, {c.Layout}", Like(a, b) && !Like(b, talk), $"{a:x} {b:x}");
        }

        (c.RowColours, c.BlockColours) = (textRows, textBlocks);
        // How it looks with plugin alerts in Home.
        c.PeopleLooks.Clear();
        c.PeopleColours.Clear();
        var shownInHome = store.HomeFrom.ToArray();
        store.SetHome([.. shownInHome, Convs.Alerts]);
        store.Clear();
        w.Open(Convs.Home);
        void Alert(string plugin, params (string Text, ushort Colour)[] parts)
        {
            var sb = new SeStringBuilder().AddText($"[{plugin}] ");
            foreach (var (part, colour) in parts)
                _ = colour > 0 ? sb.AddUiForeground(part, colour) : sb.AddText(part);
            Say(XivChatType.Debug, "", sb.Build());
        }

        Say(XivChatType.FreeCompany, Juno, "maps tomorrow at half eight?");
        Alert("Cherry Pie", ("Saved ", 0), ("3 rings", 45), (" for ", 0), ("White Mage", 500));
        Say(XivChatType.Party, Sela, "ready when you are");
        Alert("Babel", ("Auto-translate is ", 0), ("on", 45));
        Say(XivChatType.Say, "Hale Winter", "that cat knows what you did");
        Alert("Skin Censor Sync", ("The layer is ", 0), ("off", 17));
        Say(XivChatType.Say, "Miri Ashdown", "one sec, repairing");
        // Until the note from muting is gone.
        Thread.Sleep(4500);
        foreach (var part in new[] { 100, 50, 0 })
        {
            c.NameStrength = c.AlertStrength = part;
            plugin.Restyle();
            Frames(6);
            Shot("m8-strength-" + part);
        }

        store.SetHome(shownInHome);
        (c.NameStrength, c.AlertStrength) = (40, 60);
        SettingsPage("Colours", true);
        Frames(3);
        Shot("m6-strength-settings");
        text = Paint.Letters();
        Ok(
            "strength: both under Colours",
            text.Contains("Namecolours") && text.Contains("Plugincolours") && text.Contains("40%") && text.Contains("60%"),
            text
        );
        plugin.Settings.IsOpen = false;
        (c.NameStrength, c.AlertStrength) = (100, 100);
        c.PeopleColours.Clear();
        c.PeopleLooks.Clear();
        plugin.Restyle();
        plugin.Save();
        store.Clear();
        w.Open(Convs.Company);
        plugin.Previews.Drop(_ => true);
        Say(XivChatType.FreeCompany, Juno, "on fait des cartes ce soir ?");
        Babel($"[FC] {Juno}@{home}: are we doing maps tonight?");
        Say(XivChatType.FreeCompany, Me, "yes! half eight at the docks");
        Say(XivChatType.FreeCompany, Sela, "ich bringe Snacks mit :pizza:");
        Babel($"[FC] {Sela}@{home}: I'm bringing snacks :pizza:");
        Say(XivChatType.FreeCompany, Juno, "parfait, à tout à l'heure");
        Babel($"[FC] {Juno}@{home}: perfect, see you later");
        void FadeIn()
        {
            for (var i = 0; i < 6; i++)
            {
                Thread.Sleep(50);
                Frames(1);
            }
        }

        Say(XivChatType.TellIncoming, Sela, "bist du gleich da?");
        FadeIn();
        Ok("translations: a pill has the message first", Paint.Letters().Contains("Selabistdugleichda?"), Paint.Letters());
        Babel($"[Tell] {Sela}@{home}: are you there soon?");
        Thread.Sleep(4200);
        FadeIn();
        Shot("m7-translated-talk");
        var pill = Paint.Letters();
        Ok(
            "translations: then its translation",
            pill.Contains("areyoutheresoon?") && !pill.Contains("bistdugleichda?") && plugin.Previews.Up == 1,
            pill
        );
        var there = Paint.Find("areyou") ?? default;
        ImGui.GetIO().AddMousePosEvent(there.X + 20, there.Y + 5);
        Frames(4);
        Shot("m7b-pill-tip");
        Ok("translations: and what was said when you point at it", Paint.Letters().Contains("bistdugleichda?"));
        ImGui.GetIO().AddMousePosEvent(860, 20);
        Say(XivChatType.TellIncoming, Sela, "hallo?");
        FadeIn();
        Ok(
            "translations: the next message is shown as it is",
            Paint.Letters().Contains("hallo?") && !Paint.Letters().Contains("areyoutheresoon?")
        );
        plugin.Previews.Drop(_ => true);
        store.Clear();
        w.Open(Convs.Home);
        on["get_InstalledPlugins"] = before;
        plugin.PluginTags.GetType().GetField("read", Any)!.SetValue(plugin.PluginTags, default(DateTime));
        Frames(3);
    }

    private void TestRing()
    {
        const string Ring = "CherryPie_test";
        var w = plugin.Window;
        var open = false;
        alsoDraw = () =>
        {
            if (!open)
                return;
            ImGui.SetNextWindowPos(w.At + new Vector2(80, 60));
            ImGui.SetNextWindowSize(new Vector2(160, 160));
            ImGui.Begin(
                Ring,
                ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoFocusOnAppearing
            );
            ImGui.End();
        };
        int Layer(ImGuiWindowPtr window) => ImGuiP.FindWindowDisplayIndex(window);
        bool Above() => Layer(ImGuiP.FindWindowByName(Ring)) > Layer(ImGuiP.FindWindowByID(w.Key));
        open = true;
        Frames(3);
        open = false;
        Frames(3);
        ClickOn(w.At.X + 120, w.At.Y + 13);
        Frames(3);
        Ok("ring: it was left under the chat", !Above());
        open = true;
        Frames(3);
        Ok("ring: comes out above it", Above());
        ImGui.GetIO().AddMousePosEvent(w.At.X + 150, w.At.Y + 130);
        Frames(3);
        Ok("ring: and has the mouse", ImGui.GetCurrentContext().HoveredWindow.ID == ImGuiP.FindWindowByName(Ring).ID);
        open = false;
        alsoDraw = null;
        Frames(3);
    }
}
