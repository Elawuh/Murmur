using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // Tells in tabs that don't fit: the arrow stands in for them.
    private void TestArrows(Dock dock)
    {
        var (config, w) = (plugin.Config, plugin.Window);
        var io = ImGui.GetIO();
        var last = dock.Root.Tabs[^1];
        var name = Convs.ReplyTarget(last)!.Name;
        io.AddMousePosEvent(850, 540);
        Frames(2);
        // It still counts as open for half a second.
        Thread.Sleep(600);
        Frames(2);
        Say(XivChatType.TellIncoming, name, "anyone?");
        Say(XivChatType.TellIncoming, name, "hello?");
        Frames(3);
        Bright();
        Shot("j0-popout-arrow");
        var arrow = new OutOfView();
        arrow.Add(plugin, last);
        var (back, ink) = arrow.Colours(plugin.Theme);
        Ok("arrows: tells out of view are counted", plugin.Unseen(last) >= 2 && arrow.Count == plugin.Unseen(last).ToString(), arrow.Count);
        SpinWait.SpinUntil(() => Theme.Pulse() < 0.1f, 2600);
        Ok("arrows: and flash", back != arrow.Colours(plugin.Theme).Back && ink == plugin.Theme.On);
        // Which tabs fit depends on their names.
        var sums = Enumerable.Range(3, 5).Select(n => dock.Root.Tabs.Skip(n).Sum(plugin.Unseen)).ToList();
        Ok(
            "arrows: the number is on the screen",
            sums.Exists(n => n > 2 && Paint.Letters().Contains(n.ToString())),
            string.Join(" ", sums)
        );

        var keep = config.KeepPopped;
        config.KeepPopped = true;
        Frames(4);
        Bright();
        Shot("j1-rail-arrow");
        config.Theme = "Paper";
        plugin.Restyle();
        Bright();
        Shot("j2-rail-arrow-light");
        config.Theme = "Plum";
        plugin.Restyle();
        config.FlashTells = false;
        Frames(2);
        (back, _) = Calm(last);
        Ok("arrows: only the number when flashing is off", back == plugin.Theme.Accent);
        config.FlashTells = true;
        config.KeepPopped = keep;
        w.Open(last);
        Frames(4);

        (uint, uint) Calm(string conv)
        {
            var there = new OutOfView();
            there.Add(plugin, conv);
            return there.Colours(plugin.Theme);
        }
    }

    private void TestFlashFor()
    {
        var (config, w) = (plugin.Config, plugin.Window);
        ImGui.GetIO().AddMousePosEvent(850, 540);
        w.Open(Convs.Home);
        Frames(3);
        Say(XivChatType.Party, "Tam Reed", "first");
        Frames(3);
        Ok("flash for: other chats don't until you choose them", !plugin.Flashes(Convs.Party));
        config.FlashFor.Add(Convs.Party);
        config.Tabs.Add(
            new CustomTab
            {
                Id = "tab:flash",
                Name = "Friends",
                From = [Convs.Party],
            }
        );
        plugin.TabsChanged();
        w.Open(Convs.Home);
        Say(XivChatType.Party, "Tam Reed", "second");
        Say(XivChatType.FreeCompany, "Tam Reed", "elsewhere");
        Frames(3);
        Bright();
        Shot("n0-party-flash");
        Ok(
            "flash for: party does, also with Home open",
            plugin.Flashes(Convs.Party) && plugin.Unseen(Convs.Party) == 1,
            plugin.Unseen(Convs.Party)
        );
        Ok("flash for: and a tab of your own with party in it", plugin.Flashes("tab:flash"));
        Ok("flash for: but not the others", !plugin.Flashes(Convs.Company) && !plugin.Flashes(Convs.Home));
        w.Open(Convs.Party);
        Frames(3);
        Ok("flash for: opening it stops that", !plugin.Flashes(Convs.Party) && !plugin.Flashes("tab:flash"));
        plugin.Settings.IsOpen = true;
        Frames(3);
        SettingsPage("Flashing");
        Shot("n1-flash-settings");
        plugin.Settings.IsOpen = false;
        config.FlashFor.Clear();
        config.Tabs.RemoveAll(t => t.Id == "tab:flash");
        plugin.TabsChanged();
        w.Open(Convs.Home);
        Frames(3);
    }
}
