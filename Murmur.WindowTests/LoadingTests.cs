using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    private bool loading;

    // What the game shows of its interface, for cutscenes.
    private bool hudUp,
        gameHidden;
    private bool gameChat = true;

    // What the plugin still had to make when the game was first able to draw it.
    private readonly List<string> missing = [];

    private static IEnumerable<string> Missing(object plugin) =>
        plugin.GetType().GetFields(Any).Where(f => f.IsInitOnly && f.GetValue(plugin) is null).Select(f => f.Name);

    private Dalamud.Game.ClientState.Conditions.ConditionFlag? during;

    private void TestLoading()
    {
        var late = missing.Except(Missing(plugin)).ToList();
        Ok("loading: nothing is drawn before all of it is there", late.Count == 0, string.Join(",", late));
        var native = (NativeChat)typeof(Murmur.Plugin).GetField("native", Any)!.GetValue(plugin)!;
        List<bool> shown = [];
        native.Set = shown.Add;
        plugin.Config.HideNative = true;
        Frames(4);
        Ok("loading: the game's chat is hidden behind ours", shown.Count > 0 && !shown.Contains(true));

        loading = true;
        Frames(20);
        Ok("loading: ours is away", !plugin.Window.CanFocus);
        loading = false;
        Frames(10);
        Ok("loading: the game's chat never shows, during it or right after", !shown.Contains(true) && plugin.Window.CanFocus);

        // Not loading, and still not drawn: something else is wrong, so the game's chat is there to use.
        plugin.Window.IsOpen = false;
        Thread.Sleep(1100);
        Frames(5);
        Ok("loading: it does come back when ours can't show", shown[^1]);
        plugin.Window.IsOpen = true;
        Frames(4);
        Ok("loading: and goes again with ours", !shown[^1]);
        TestScenes(shown);
        plugin.Config.HideNative = false;
        Frames(3);
        Ok("loading: and shows when the setting is off", shown[^1]);
        TestWarmUp();
    }

    private void TestScenes(List<bool> shown)
    {
        const Dalamud.Game.ClientState.Conditions.ConditionFlag Scene = Dalamud
            .Game
            .ClientState
            .Conditions
            .ConditionFlag
            .OccupiedInCutSceneEvent;
        shown.Clear();
        (during, hudUp, gameChat) = (Scene, true, true);
        Frames(6);
        Ok("scene: ours stays as long as the game's interface does", plugin.Window.CanFocus && !shown.Contains(true));
        (hudUp, gameChat) = (false, false);
        Frames(6);
        Thread.Sleep(1100);
        Frames(6);
        Ok("scene: in a cutscene without chat there is neither", !plugin.Window.CanFocus && !shown.Contains(true));
        // The interface is back while it still counts as a cutscene.
        (hudUp, gameChat) = (true, true);
        Frames(6);
        during = null;
        Frames(6);
        Ok("scene: the game's chat doesn't show on the way out", plugin.Window.CanFocus && !shown.Contains(true));

        (during, hudUp) = (Scene, false);
        Frames(6);
        Thread.Sleep(1100);
        Frames(6);
        Ok("scene: nor in one with chat, where Enter opens ours", !shown.Contains(true) && !plugin.Window.CanFocus && plugin.TakesMenus);
        plugin.Window.Focus(null, "");
        Frames(6);
        Ok("scene: which it does", !shown.Contains(true) && plugin.Window.CanFocus && plugin.Window.Input.Active);
        Press(ImGuiKey.Escape);
        during = null;
        Frames(6);

        shown.Clear();
        (gameHidden, gameChat) = (true, false);
        plugin.Window.IsOpen = false;
        Thread.Sleep(1100);
        Frames(6);
        (gameHidden, gameChat) = (false, true);
        Frames(2);
        plugin.Window.IsOpen = true;
        Frames(6);
        Ok("scene: nor when the interface was hidden and comes back", plugin.Window.CanFocus && !shown.Contains(true));

        // Switched off while the game has it hidden: it is given back with the rest.
        gameChat = false;
        plugin.Config.HideNative = false;
        Frames(3);
        Ok("scene: what the game hides isn't shown by us", !shown.Contains(true));
        gameChat = true;
        Frames(3);
        Ok("scene: it is given back after", shown[^1]);
        plugin.Config.HideNative = true;
        hudUp = false;
        Frames(3);
    }

    private void TestWarmUp()
    {
        var (warm, starting) = (typeof(Murmur.Plugin).GetField("warmUp", Any)!, typeof(Murmur.Plugin).GetField("starting", Any)!);
        var draw = typeof(Murmur.Plugin).GetMethod("Draw", Any)!;
        var was = warm.GetValue(plugin);
        bool Drawn()
        {
            onUpdate!.DynamicInvoke(Murmur.Svc.Framework);
            ImGui.NewFrame();
            draw.Invoke(plugin, null);
            ImGui.Render();
            return ImGui.GetDrawData().CmdListsCount > 0;
        }

        using var gate = new ManualResetEventSlim();
        WarmUp.Patience = TimeSpan.FromMinutes(1);
        using (var held = new WarmUp(gate.Wait))
        {
            warm.SetValue(plugin, held);
            starting.SetValue(plugin, true);
            Ok("starting: nothing is drawn until the code is ready", !Drawn() && !Drawn());
            WarmUp.Patience = TimeSpan.Zero;
            Ok("starting: but it doesn't wait forever", Drawn());
            WarmUp.Patience = TimeSpan.FromMinutes(1);
            Ok("starting: and once is enough", Drawn());
            starting.SetValue(plugin, true);
            gate.Set();
            SpinWait.SpinUntil(() => held.Done, 60000);
            Ok("starting: drawn when it is", held.Done && Drawn());
            Ok("starting: ours and what it uses", held.Ready > 8000, held.Ready);
        }

        WarmUp.Patience = TimeSpan.Zero;
        warm.SetValue(plugin, was);
        Frames(3);
    }
}
