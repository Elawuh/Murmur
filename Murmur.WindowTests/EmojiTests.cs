using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Lumina.Excel.Sheets;
using Murmur;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestEmoji()
    {
        const string Miri = "Miri Ashdown";
        var world = Svc.Data.GetExcelSheet<World>().GetRow(56).Name.ExtractText();
        plugin.People.ReadFriends = () => [(Miri, world)];
        plugin.People.ReadNearby = () => [(100, Miri, world)];
        plugin.People.AskSync = (_, _) => [100];
        plugin.People.Refresh();
        plugin.Store.Clear();
        void Theirs(string s) => Say(XivChatType.TellIncoming, Miri, s, 56);
        Theirs("how whar");
        Theirs("looks maovelous");
        Say(XivChatType.TellOutgoing, Miri, "tail", 56);
        Theirs("what about that game");
        Theirs(":older_man:");
        Theirs("we just lost..");
        Say(XivChatType.TellOutgoing, Miri, ":oh:", 56);
        Theirs("but when i win i go up like 2 ranks :older_man:");
        plugin.Window.Open(Convs.Tell(Miri, world));
        Frames(8);
        Shot("60-emoji-line");
        string See()
        {
            Frames(2);
            return Paint.Letters();
        }
        Ok(
            "a line with only an emoji leaves the rest alone",
            See() is var all && all.Contains("howwhar") && all.Contains("whataboutthatgame") && all.Contains("wejustlost.."),
            all
        );
        Say(XivChatType.TellOutgoing, Miri, ":pizza: first", 56);
        Ok("nor does an emoji at the start", See() is var own && own.Contains("whataboutthatgame") && own.Contains("first"), own);
        plugin.HideNames(true);
        Ok("nor with names hidden", See() is var bars && bars.Contains("whataboutthatgame") && bars.Contains("wejustlost.."), bars);
        plugin.HideNames(false);
        foreach (var layout in new[] { Layout.Rows, Layout.Blocks })
        {
            plugin.Config.Layout = layout;
            plugin.Save();
            Ok("in either layout", See() is var both && both.Contains("whataboutthatgame") && both.Contains("first"), both);
            // The first of them may be above what fits.
            ImGui.GetIO().AddMousePosEvent(plugin.Window.At.X + 200, plugin.Window.At.Y + 120);
            Frames(2);
            ImGui.GetIO().AddMouseWheelEvent(0, 10);
            Ok("also the first one, further up", See() is var up && up.Contains("howwhar"), up);
            ImGui.GetIO().AddMouseWheelEvent(0, -20);
            Frames(3);
        }
    }
}
