using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private const float PairsWidth = 440;

    private void TakeOverview()
    {
        var config = plugin.Config;
        Arrange();
        Shot("overview");
        plugin.Side.Show("");
        plugin.People.AskSync = (p, _) => p == "LightlessSync" ? [200, 300] : null;
        plugin.People.Refresh();
        ImGui.SetWindowSize("Murmur###MurmurMain", new Vector2(560, 452));
        Frames(6);
        config.Layout = Murmur.Layout.Rows;
        plugin.Save();
        Frames(6);
        Shot("rows");
        var theme = plugin.Theme;
        Ok("rows: party text has the party colour", Paint.InkOf("onesec,") == theme.Colour(Convs.Party), $"{Paint.InkOf("onesec,"):x8}");
        Ok("rows: linkshell text has its own", Paint.InkOf("anyonefora") == theme.Colour("cw1"), $"{Paint.InkOf("anyonefora"):x8}");
        Ok("rows: say stays plain", Paint.InkOf("thatcatknows") == theme.Ink, $"{Paint.InkOf("thatcatknows"):x8}");
        config.RowColours = false;
        plugin.Save();
        Frames(3);
        Ok("rows: all plain when switched off", Paint.InkOf("onesec,") == theme.Ink, $"{Paint.InkOf("onesec,"):x8}");
        config.RowColours = true;
        plugin.Save();
        config.Layout = Murmur.Layout.Blocks;
        plugin.Save();
        Frames(3);
        Ok("blocks: text is plain as before", Paint.InkOf("onesec,") == theme.Ink, $"{Paint.InkOf("onesec,"):x8}");
        config.BlockColours = true;
        plugin.Save();
        Frames(3);
        Shot("blocks");
        config.Theme = "Smoke";
        plugin.Restyle();
        plugin.Window.Open("cw1");
        Frames(6);
        Shot("blocks-linkshell");
        plugin.Window.Open(Convs.Home);
        Frames(6);
        Shot("blocks-smoke");
        config.Theme = "Plum";
        plugin.Restyle();
        Frames(3);
        Ok(
            "blocks: party text can have the party colour",
            Paint.InkOf("onesec,") == theme.Colour(Convs.Party),
            $"{Paint.InkOf("onesec,"):x8}"
        );
        Ok(
            "blocks: your own keep dark text",
            Paint.InkOf("norush") == Theme.InkOn(theme.Colour(Convs.Party)),
            $"{Paint.InkOf("norush"):x8}"
        );
        Ok("blocks: say stays plain", Paint.InkOf("thatcatknows") == theme.Ink, $"{Paint.InkOf("thatcatknows"):x8}");
        config.BlockColours = false;
        plugin.Save();
        SettingsWindowShows("Colourtextbychannel");
        TestOtherPlugins();
        TestPairs();
        TestKeptDrawing();
    }

    private void Arrange()
    {
        const string Sela = "Sela Marsh";
        var (w, config, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        FillChat();
        foreach (var c in new[] { Convs.Company, Convs.Party })
            w.TogglePop(c);
        w.Open(Convs.Home);
        Frames(6);
        Docks.Drop(
            config.Docks,
            config.Docks.Single(d => d.Find(Convs.Party) is not null),
            config.Docks.Single(d => d.Find(Convs.Company) is not null).Root,
            DockSide.Below
        );
        plugin.SyncPopouts();
        Frames(3);
        var both = config.Docks.Single(d => !d.Tells).Id;
        ImGui.SetWindowPos("Murmur###MurmurMain", new Vector2(24, 230));
        ImGui.SetWindowSize("Murmur###MurmurMain", new Vector2(560, 452));
        ImGui.SetWindowPos($"x###MurmurPop{both}", new Vector2(708, 290));
        ImGui.SetWindowSize($"x###MurmurPop{both}", new Vector2(382, 392));
        ImGui.SetWindowPos("x###MurmurPoptells", new Vector2(708, 24));
        ImGui.SetWindowSize("x###MurmurPoptells", new Vector2(382, 240));
        w.Open(Convs.Tell(Sela, here));
        Frames(4);
        w.Open(Convs.Home);
        ImGui.GetIO().AddMousePosEvent(620, 100);
        Frames(60);
        ShowPairs();
    }

    private void FillChat()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Miri = "Miri Ashdown",
            Sela = "Sela Marsh",
            Corin = "Corin Bly",
            Me = "Wren Halloway";
        var (config, here) = (plugin.Config, plugin.HomeWorld);
        plugin.People.ReadFriends = () => [(Hale, here), (Sela, here)];
        plugin.People.ReadNearby = () => [(100, Hale, here), (200, Juno, here), (300, Sela, here), (400, Corin, here), (500, Miri, here)];
        plugin.People.AskSync = (p, _) => p == "LightlessSync" ? [200, 300] : null;
        plugin.People.Refresh();
        config.TellWindow = true;
        Names.LinkshellName = c => c == "cw1" ? "Moonlit Teahouse" : "";
        Say(XivChatType.Say, Miri, "evening all! is the couch taken?");
        Say(XivChatType.Say, Juno, "by a cat, so yes :smile_cat:");
        Say(XivChatType.StandardEmote, Hale, "Hale Winter gently pats the cat.");
        Say(XivChatType.Say, Juno, "wait, it let you?");
        Say(XivChatType.Say, Juno, "it bit me yesterday :sob:");
        Say(XivChatType.FreeCompany, Sela, "maps tomorrow at half eight? bring food :pizza:");
        Say(XivChatType.FreeCompany, Me, "yes! I'll bring snacks :heart:");
        Say(XivChatType.FreeCompany, Corin, "count me in");
        Say(XivChatType.Party, Hale, "ready when you are");
        Say(XivChatType.Party, Miri, "one sec, repairing");
        Say(XivChatType.Party, Me, "no rush :tea:");
        Say(XivChatType.CrossLinkShell1, Juno, "anyone for a hunt train?");
        Say(XivChatType.CrossLinkShell1, Hale, "give me five minutes");
        Say(XivChatType.Say, Corin, "that cat knows what you did");
        Say(XivChatType.TellIncoming, Sela, "are you around later?");
        Say(XivChatType.TellOutgoing, Sela, "after dinner, yes!");
        Say(XivChatType.TellIncoming, Sela, "perfect, I found the glam you wanted :sparkles:");
        Say(XivChatType.TellIncoming, Juno, "psst");
        Say(XivChatType.TellIncoming, Miri, "got a minute?");
    }

    private void ShowPairs()
    {
        ImGui.SetWindowSize("Murmur###MurmurMain", new Vector2(PairsWidth, 452));
        SamplePairs();
        Frames(60);
    }

    private void SamplePairs()
    {
        var stats = plugin.PairStats;
        var now = DateTime.UtcNow;
        SyncPair Pair(string plugin, nint who, PairKind kind, long mb, bool sound = false) =>
            new(plugin, "U" + who, kind, [])
            {
                Address = who,
                HasProfile = true,
                Cost = ModCost.FromSync(mb * PairTestData.Mb, mb * 1500, mb * PairTestData.Mb),
                Sound = sound ? new Heard(now, true) : null,
                Animations = who == 200 ? ["chara/emote/dance01.pap"] : [],
            };
        plugin.People.AskSync = (p, _) => p == "LightlessSync" ? [200, 300, 500] : [300, 400];
        plugin.People.Refresh();
        stats.ReadSyncs = _ =>
            [
                Pair(SyncInside.Lightless, 200, PairKind.Direct, 393, true),
                Pair(SyncInside.Lightless, 300, PairKind.Direct, 263),
                Pair(SyncInside.PlayerSync, 300, PairKind.Direct, 250),
                Pair(SyncInside.PlayerSync, 400, PairKind.Zone, 120),
                Pair(SyncInside.Lightless, 500, PairKind.Shell, 88),
            ];
        stats.ReadBroadcasts = () =>
            new(
                [new Finder("Hale Winter", plugin.HomeWorld)],
                [new OpenShell(SyncInside.Lightless, "Lantern Night", "Hale Winter", 0, false)]
            );
        stats.ReadState = _ => "Connected";
        stats.Mods.Listen = (_, _) => { };
        stats.Mods.ReadMoves = who => who == 200 ? [1] : [];
        stats.Mods.NameOf = _ => "emote/dance01";
        stats.Mods.ReadEffects = _ => [300];
        plugin.Side.Show(SidePanel.Pairs);
        Thread.Sleep(550);
        Frames(3);
    }

    private void TestOtherPlugins()
    {
        var was = OtherPlugins.State;
        var chatTwo = PluginState.On;
        var asked = new HashSet<string>();
        OtherPlugins.State = n =>
        {
            asked.Add(n);
            return n switch
            {
                OtherPlugins.ChatTwo => chatTwo,
                "Moodles" => PluginState.On,
                "Lifestream" => PluginState.Off,
                _ => PluginState.Missing,
            };
        };
        var opened = "";
        Murmur.UI.Draw.OpenInstaller = n => opened = n;
        Look();
        Shot("chat2");
        Ok("chat 2: a warning shows when it's on", Paint.Letters().Contains("Chat2isontoo"));
        var at = LineOf("Turnitoff");
        ClickOn(at.X + 8, at.Y + 9);
        Ok("chat 2: the button opens the plugin list", opened == "Chat 2", opened);
        foreach (var name in new[] { "LightlessSync", "MareSempiterne", "ChatAlerts" })
            asked.Remove(name);
        SettingsPage("Integrations", true);
        Ok(
            "integrations: asks for each plugin by its real name",
            new[] { "LightlessSync", "MareSempiterne", "ChatAlerts" }.All(asked.Contains),
            string.Join(", ", asked)
        );
        Shot("integrations");
        var page = Paint.Letters();
        Ok(
            "integrations: says what is on, off and missing",
            page.Contains("Off") && page.Contains("Notinstalled") && page.Contains("Moodles"),
            page
        );
        TestPerformancePage();
        plugin.Settings.IsOpen = false;
        Look();
        plugin.HideChatTwoWarning = true;
        Look();
        Ok("chat 2: the warning can be hidden", !Paint.Letters().Contains("Chat2isontoo"));
        chatTwo = PluginState.Off;
        Look();
        chatTwo = PluginState.On;
        Look();
        Ok("chat 2: it's back the next time it's turned on", Paint.Letters().Contains("Chat2isontoo"));
        OtherPlugins.State = was;
        Look();
        Ok("chat 2: no warning without it", !Paint.Letters().Contains("Chat2isontoo"));

        void Look()
        {
            typeof(Murmur.Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
            Frames(4);
        }
    }

    private void SettingsWindowShows(string option)
    {
        SettingsPage("Colours", true);
        Ok("settings: the option shows in blocks", Paint.Letters().Contains(option));
        plugin.Settings.IsOpen = false;
        Frames(2);
    }
}
