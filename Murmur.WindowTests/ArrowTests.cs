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
        Ok(
            "arrows: tells out of view are counted",
            arrow.Tells >= 2 && arrow.Tells == plugin.Unseen(last),
            (last, name, arrow.Tells, string.Join(" ", dock.Root.Tabs))
        );
        Ok("arrows: and flash", back != plugin.Theme.Accent && ink == plugin.Theme.On);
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
}
