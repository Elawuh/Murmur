using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    // What a quiet moment costs: an open chat, popouts and side tabs with nobody saying anything.
    private void TestCost()
    {
        Arrange();
        plugin.Settings.IsOpen = false;
        ImGui.GetIO().AddMousePosEvent(620, 100);
        var asked = 0;
        var state = OtherPlugins.State;
        OtherPlugins.State = n =>
        {
            asked++;
            return state(n);
        };
        Frames(240);
        asked = 0;
        var (frames, until) = (0, DateTime.Now.AddSeconds(2.5));
        while (DateTime.Now < until)
        {
            Frames(1);
            frames++;
        }

        OtherPlugins.State = state;

        var parts = Enum.GetValues<Part>().Where(p => p != Part.Settings).ToList();
        foreach (var p in parts.OrderByDescending(plugin.Cost.Bytes))
            if (plugin.Cost.Bytes(p) > 0 || plugin.Cost.Average(p) > 0.002)
                Console.WriteLine($"window checks: {p, -13} {plugin.Cost.Average(p):0.000} ms {plugin.Cost.Bytes(p), 7} bytes");
        Console.WriteLine($"window checks: plugins asked about {asked / (double)frames:0.0} times a frame, {frames} frames");
        var bytes = parts.Sum(plugin.Cost.Bytes);
        Ok("cost: a quiet moment leaves little to clean up", bytes is > 0 and < 90_000, $"{bytes} bytes a frame");
    }
}
