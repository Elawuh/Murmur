using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    private bool loading;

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
        plugin.Config.HideNative = false;
        Frames(3);
        Ok("loading: and shows when the setting is off", shown[^1]);
        TestWarmUp();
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
