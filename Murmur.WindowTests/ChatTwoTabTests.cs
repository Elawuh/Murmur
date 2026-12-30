using System.Text.Json;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    private void TestChatTwoTabs()
    {
        static object Tab(string name, string[] channels, int? channel = null, bool temporary = false) =>
            new
            {
                Name = name,
                SelectedChannels = channels
                    .ToDictionary(c => c, _ => (object)new { Item1 = 4094, Item2 = 4094 })
                    .Prepend(new("$type", "x"))
                    .ToDictionary(),
                Channel = channel,
                IsTempTab = temporary,
            };
        var json = JsonSerializer.Serialize(
            new
            {
                Tabs = new[]
                {
                    Tab("Chat", ["Say", "Yell", "Shout", "CustomEmote", "TellIncoming", "TellOutgoing", "FreeCompany"], 6),
                    Tab("Shells", ["Linkshell8", "Linkshell1", "CrossLinkshell3"], 11),
                    Tab("Company", ["FreeCompany"]),
                    Tab("Talking", ["NpcDialogue"]),
                    Tab(
                        "System",
                        ["Echo", "PvpTeamAnnouncement", "NoviceNetworkSystem", "RetainerSale", "System", "Error", "Sign", "GatheringSystem"]
                    ),
                    Tab("Fight", ["Damage", "LoseDebuff", "NpcAnnouncement"]),
                    Tab("Juno Farrow", ["TellIncoming"], 0),
                    Tab("For now", ["Say"], null, true),
                    Tab("Extra", ["ExtraChatLinkshell1"]),
                    Tab("", ["Party", "CrossParty", "Alliance"]),
                },
            }
        );
        var found = ChatTwoTabs.Read(json);
        string Of(string name) => found.Find(t => t.Name == name) is { } t ? string.Join(" ", t.From) : "none";
        Ok("chat 2 tabs: the ones that can be copied", found.Count == 7, string.Join(", ", found.Select(t => t.Name)));
        Ok("chat 2 tabs: channels", Of("Chat") == "say yell shout emote tells fc", Of("Chat"));
        Ok("chat 2 tabs: linkshells", Of("Shells") == "ls8 ls1 cw3", Of("Shells"));
        Ok("chat 2 tabs: where it writes", found[0].Reply == "fc" && found[1].Reply == "cw3", found[0].Reply + " " + found[1].Reply);
        Ok("chat 2 tabs: only some of the game log", Of("Talking") == "log:npcs", Of("Talking"));
        Ok(
            "chat 2 tabs: notices don't bring in a whole channel",
            Of("System") == "alerts:echo alerts:sales log:system log:errors log:crafting log:other",
            Of("System")
        );
        Ok("chat 2 tabs: battle", Of("Fight") == "battle log:npcs", Of("Fight"));
        Ok("chat 2 tabs: one without a name", Of("Chat 2") == "party alliance", Of("Chat 2"));
        Ok("chat 2 tabs: nothing in it", ChatTwoTabs.Read("{}").Count == 0);

        var c = plugin.Config;
        var had = c.Tabs.ToList();
        c.Tabs.Clear();
        File.WriteAllText(plugin.ChatTwoFile, json);
        var said = plugin.CopyChatTwoTabs();
        Ok("chat 2 tabs: copied", c.Tabs.Count == 7 && said == "7 tabs copied.", said);
        Ok("chat 2 tabs: each is one of its own", c.Tabs.Select(t => t.Id).Distinct().Count() == 7);
        said = plugin.CopyChatTwoTabs();
        Ok("chat 2 tabs: not twice", c.Tabs.Count == 7 && said.StartsWith("There was nothing new"), said);
        plugin.Settings.IsOpen = true;
        plugin.Settings.EditTab(c.Tabs[0].Id);
        Frames(12);
        Shot("99-chat-two-tabs");
        plugin.Settings.IsOpen = false;
        File.WriteAllText(plugin.ChatTwoFile, "not this");
        said = plugin.CopyChatTwoTabs();
        Ok("chat 2 tabs: one that can't be read", said.StartsWith("That didn't work"), said);
        File.Delete(plugin.ChatTwoFile);
        c.Tabs.Clear();
        c.Tabs.AddRange(had);
        plugin.TabsChanged();
        Frames(3);
    }
}
