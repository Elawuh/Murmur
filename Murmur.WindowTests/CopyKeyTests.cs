using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using Murmur;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // Whether the game gets to see a Ctrl+C.
    private void TestHeldCopy(Action select)
    {
        var down = new HashSet<VirtualKey>();
        var state = typeof(Svc).GetProperties(Any).Single(p => p.PropertyType == typeof(IKeyState));
        var before = state.GetValue(null);
        state.SetValue(null, Fake.Of<IKeyState>(("get_Item", a => a![0] is VirtualKey k && down.Contains(k)), ("set_Item", a =>
                {
                    if (a![0] is VirtualKey k && a[1] is false)
                        down.Remove(k);
                    return null;
                })));

        // What is left of the keys by the time the game looks.
        bool GameGets(params VirtualKey[] keys)
        {
            copied.Clear();
            down.Clear();
            down.UnionWith(keys);
            StreamView.HoldCopy();
            var got = down.Contains(VirtualKey.C);
            Frames(3);
            down.Clear();
            Thread.Sleep(120);
            Frames(2);
            return got;
        }

        ImGui.GetIO().AddMousePosEvent(-1, -1);
        Frames(2);
        Ok("copy key: the game's with nothing highlighted", GameGets(VirtualKey.CONTROL, VirtualKey.C) && copied.Count == 0, copied.Count);
        select();
        Ok("copy key: ours with text highlighted", !GameGets(VirtualKey.CONTROL, VirtualKey.C));
        Ok("copy key: and it is copied once", copied is ["number 27 of"], string.Join(" | ", copied));
        Ok("copy key: C alone stays the game's", GameGets(VirtualKey.C) && copied.Count == 0, copied.Count);
        Ok("copy key: still ours the second time", !GameGets(VirtualKey.CONTROL, VirtualKey.C) && copied.Count == 1, copied.Count);
        ImGui.SetWindowFocus((string)null!);
        Frames(4);
        Ok("copy key: the game's away from the chat", GameGets(VirtualKey.CONTROL, VirtualKey.C) && copied.Count == 0, copied.Count);
        state.SetValue(null, before);
    }
}
