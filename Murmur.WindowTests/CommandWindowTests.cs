using System.Collections.ObjectModel;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Plugin.Services;
using Murmur;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestCommandWindows()
    {
        const string Theirs = "Sunbun settings",
            Other = "Another plugin";
        var (w, box, was) = (plugin.Window, plugin.Outbox, Svc.Commands);
        var (submit, run) = (box.Submit, plugin.CommandWindows.Run);
        var known = new Dictionary<string, IReadOnlyCommandInfo>
        {
            ["/sunbun"] = new CommandInfo((_, _) => { }),
            ["/sunbunopen"] = new CommandInfo((_, _) => { }),
        };
        var property = typeof(Svc).GetProperties(Any).Single(p => p.PropertyType == typeof(ICommandManager));
        property.SetValue(
            null,
            Fake.Of<ICommandManager>(("get_Commands", _ => new ReadOnlyDictionary<string, IReadOnlyCommandInfo>(known)))
        );
        var (open, other, ran) = (false, true, 0);
        bool Do(string line)
        {
            ran++;
            open = line.StartsWith("/sunbunopen") || !open;
            return true;
        }

        box.Submit = b => Do(Encoding.UTF8.GetString(b));
        plugin.CommandWindows.Run = Do;
        void One(string name, Vector2 at, Vector2 size)
        {
            ImGui.SetNextWindowPos(at, ImGuiCond.FirstUseEver);
            ImGui.SetNextWindowSize(size, ImGuiCond.FirstUseEver);
            ImGui.Begin(name);
            ImGui.End();
        }

        alsoDraw = () =>
        {
            if (open)
                One(Theirs, new Vector2(620, 60), new Vector2(260, 200));
            if (other)
                One(Other, new Vector2(600, 40), new Vector2(320, 260));
        };
        int Layer(string window) => ImGuiP.FindWindowDisplayIndex(ImGuiP.FindWindowByName(window));
        bool InFront() => open && Layer(Theirs) > Layer(Other);
        void Bury()
        {
            ImGuiP.BringWindowToDisplayFront(ImGuiP.FindWindowByName(Other));
            Frames(2);
        }

        void Send(string line)
        {
            ran = 0;
            w.Input.SetText(line, line.Length);
            w.Input.Send();
            Frames(25);
        }

        w.Open(Convs.Near);
        w.Input.SetTarget(Target.Say);
        Frames(4);
        Send("/sunbun");
        Ok("command windows: opens as always, in front", InFront() && ran == 1, (open, ran));
        Send("/sunbun");
        Ok("command windows: closes when it's in sight", !open && ran == 1, (open, ran));

        open = true;
        Frames(3);
        Bury();
        Send("/sunbun");
        Ok("command windows: comes forward from behind another", InFront() && ran == 2, (open, ran, Layer(Theirs), Layer(Other)));
        Shot("s1-command-window");
        Bury();
        Send("/sunbunopen");
        Ok("command windows: also with one that only opens it", InFront() || ran == 1, (open, ran));
        Bury();
        Send("/sunbunopen");
        Bury();
        Send("/sunbun now");
        Ok("command windows: one with more after it is left alone", ran == 1, ran);

        open = true;
        Frames(3);
        ImGui.SetWindowCollapsed(Theirs, true);
        Frames(3);
        Send("/sunbun");
        Ok("command windows: unfolds", InFront() && !ImGuiP.FindWindowByName(Theirs).Collapsed && ran == 2, (open, ran));

        // Only a corner of it under the other.
        ImGui.SetWindowPos(Theirs, new Vector2(860, 240));
        Bury();
        Send("/sunbun");
        Ok("command windows: a covered corner is still in sight", !open && ran == 1, (open, ran));

        plugin.Config.RaiseWindows = false;
        open = true;
        Frames(3);
        ImGui.SetWindowPos(Theirs, new Vector2(620, 60));
        Bury();
        Send("/sunbun");
        Ok("command windows: can be turned off", !open && ran == 1, (open, ran));
        plugin.Config.RaiseWindows = true;

        // Two tabs in one window, with the other one showing.
        open = true;
        Frames(3);
        var node = ImGuiP.DockBuilderAddNode();
        ImGuiP.DockBuilderSetNodePos(node, new Vector2(600, 40));
        ImGuiP.DockBuilderSetNodeSize(node, new Vector2(320, 260));
        ImGuiP.DockBuilderDockWindow(Theirs, node);
        ImGuiP.DockBuilderDockWindow(Other, node);
        ImGuiP.DockBuilderFinish(node);
        Frames(4);
        ImGui.SetWindowFocus(Other);
        Frames(4);
        bool Shows() => ImGuiP.FindWindowByName(Theirs).DockTabIsVisible;
        var hidden = ImGuiP.FindWindowByName(Theirs).DockIsActive && !Shows();
        Send("/sunbun");
        Shot("s2-command-tab");
        Ok("command windows: shows the tab of one that is docked", hidden && open && Shows() && ran == 2, (hidden, open, ran));
        ImGuiP.DockBuilderRemoveNode(node);

        (open, other) = (false, false);
        Frames(3);
        alsoDraw = null;
        (box.Submit, plugin.CommandWindows.Run) = (submit, run);
        property.SetValue(null, was);
        w.Input.SetText("", 0);
        Frames(3);
    }
}
