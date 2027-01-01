using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private bool firstStart;

    private void TestStart()
    {
        var (c, start) = (plugin.Config, plugin.Start);
        var (layout, size, hide) = (c.Layout, c.FontSizePt, c.HideNative);
        bool Shows() => Paint.Letters().Contains("WelcometoMurmur");
        void Press(string label)
        {
            Frames(2);
            var at = Paint.Find(label) ?? new Vector2(-1);
            ClickOn(at.X + 4, at.Y + 4);
        }

        Ok("start: opens by itself for someone new", firstStart);
        Configuration? saved = new() { FontSizePt = 14 };
        Ok("start: but not with settings from before", !new SettingsFile(() => saved, _ => { }, () => null, _ => { }).Load().Welcome);
        saved = null;
        Ok("start: also until it was answered", new SettingsFile(() => saved, x => saved = x, () => null, _ => { }).Load().Welcome);

        (c.Layout, c.FontSizePt, c.HideNative, c.Welcome, start.IsOpen) = (Layout.Blocks, 12, false, true, true);
        plugin.RebuildFont();
        Frames(4);
        Shot("104-start");
        Ok("start: shows", Shows());
        Press("Featuresandcommands");
        Frames(3);
        Press("Commandsandtips");
        Frames(3);
        Shot("104-start-help");
        Ok("start: has the commands", Paint.Letters().Contains("/murmurconfig"));
        Press("Back");
        Press("Rows");
        Ok("start: rows", c.Layout == Layout.Rows);
        Press("Hide");
        Ok("start: hides the game's chat", c.HideNative);
        Press("Keep");
        Ok("start: or keeps it", !c.HideNative);
        // The size changes while the windows are being drawn, and a popout is drawn after this one.
        var tell = Convs.Tell("Juno Farrow", "Leviathan");
        c.Popouts.Add(tell);
        plugin.SyncPopouts();
        Frames(4);
        ImGui.SetWindowPos(c.Docks.Select(d => "###MurmurPop" + d.Id).Single(), new Vector2(640, 330));
        Frames(4);
        Shot("104-start-popout");
        Press("Large");
        Frames(4);
        Ok("start: larger text with a tell popped out", plugin.IsPopped(tell));
        c.Popouts.Remove(tell);
        plugin.SyncPopouts();
        Frames(2);
        Ok("start: larger text", c.FontSizePt == 14 && Shows(), c.FontSizePt);
        Shot("105-start-large");
        Press("Startchatting");
        Frames(2);
        Ok("start: gone for good", !start.IsOpen && !c.Welcome && !Shows());

        start.IsOpen = true;
        Frames(3);
        Press("Moresettings");
        Frames(3);
        Ok("start: leads to the settings", !start.IsOpen && plugin.Settings.IsOpen);
        plugin.Settings.IsOpen = false;
        (c.Layout, c.FontSizePt, c.HideNative) = (layout, size, hide);
        plugin.RebuildFont();
        Frames(4);
    }
}
