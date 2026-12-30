using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestLayers()
    {
        const string Juno = "Juno Farrow",
            Other = "Another plugin";
        var (config, w) = (plugin.Config, plugin.Window);
        var tell = Convs.Tell(Juno, plugin.HomeWorld);
        config.Docks.Clear();
        config.Popouts.Clear();
        config.Popouts.Add(tell);
        plugin.SyncPopouts();
        w.Open(Convs.Near);
        var menu = false;
        alsoDraw = () =>
        {
            ImGui.SetNextWindowPos(new Vector2(560, 40), ImGuiCond.Appearing);
            ImGui.SetNextWindowSize(new Vector2(320, 260), ImGuiCond.Appearing);
            if (ImGui.Begin(Other))
            {
                if (menu)
                    ImGui.OpenPopup("menu");
                if (ImGui.BeginPopup("menu"))
                {
                    ImGui.TextUnformatted("something");
                    ImGui.EndPopup();
                }
            }

            ImGui.End();
        };
        Frames(4);
        var dock = config.Docks.Single();
        var name = "###MurmurPop" + dock.Id;
        ImGui.SetWindowPos(name, new Vector2(590, 70));
        ImGui.SetWindowSize(name, new Vector2(240, 180));
        Frames(3);
        int Layer(string window) => ImGuiP.FindWindowDisplayIndex(ImGuiP.FindWindowByName(window));
        bool Buried() => Layer(name) < Layer(Other);
        void UseOther()
        {
            ClickOn(860, 285);
            Frames(3);
        }

        foreach (var window in new[] { w.WindowName, name })
        {
            var parent = ImGuiP.FindWindowByName(window).WindowClass.ParentViewportId;
            Ok("layers: belongs to the game when outside it, so clicking the game doesn't cover it", parent == uint.MaxValue, parent);
        }

        UseOther();
        Shot("i0-buried");
        Ok("layers: another window can cover a popout", Buried());
        Say(XivChatType.TellIncoming, Juno, "are you there?");
        Frames(4);
        Shot("i1-new-tell");
        Ok("layers: a new tell brings it forward", !Buried());
        Ok(
            "layers: but what you were using keeps the keyboard",
            ImGui.GetCurrentContext().NavWindow.ID == ImGuiP.FindWindowByName(Other).ID
        );
        UseOther();
        Say(XivChatType.Say, Juno, "just chatting");
        Frames(4);
        Ok("layers: other messages don't", Buried());
        ClickOn(w.At.X + 120, w.At.Y + 13);
        Frames(4);
        Ok("layers: using the main window brings them along", !Buried());

        UseOther();
        ImGui.SetWindowPos(name, w.At + new Vector2(100, 60));
        ImGui.GetIO().AddMousePosEvent(w.At.X + 150, w.At.Y + 100);
        Frames(3);
        ImGui.SetWindowFocus(ImGuiP.FindWindowByID(w.Key).Name);
        Frames(4);
        Ok(
            "layers: except one that would end up under the mouse",
            Layer(name) < ImGuiP.FindWindowDisplayIndex(ImGuiP.FindWindowByID(w.Key))
        );
        ImGui.SetWindowPos(name, new Vector2(590, 70));
        Frames(3);

        dock.OnTop = true;
        UseOther();
        Shot("i2-on-top");
        Ok("layers: one kept on top stays there", !Buried());
        menu = true;
        Frames(4);
        var popup = ImGui.GetCurrentContext().OpenPopupStack[0].Window;
        Ok("layers: but not over an open menu", Layer(name) < ImGuiP.FindWindowDisplayIndex(popup));
        menu = false;
        Press(ImGuiKey.Escape, 2);
        dock.OnTop = false;

        alsoDraw = null;
        config.Popouts.Clear();
        plugin.SyncPopouts();
        Frames(3);
    }
}
