using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using Murmur;
using Murmur.Game;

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

        var fingers = new HashSet<VirtualKey>();
        var real = SelectKeys.StillDown;
        SelectKeys.StillDown = fingers.Contains;

        // What is left of the last one by the time the game looks, also when it repeats.
        bool GameGets(params VirtualKey[] keys)
        {
            copied.Clear();
            fingers.UnionWith(keys);
            var got = false;
            for (var i = 0; i < 3; i++)
            {
                down.UnionWith(keys);
                SelectKeys.Update();
                got |= down.Contains(keys[^1]);
                Frames(2);
            }

            fingers.Clear();
            down.Clear();
            SelectKeys.Update();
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
        Ok("select keys: Ctrl+Esc stays the game's", GameGets(VirtualKey.CONTROL, VirtualKey.ESCAPE));
        Ok("select keys: and A alone", GameGets(VirtualKey.A));

        Ok("select keys: Ctrl+A is ours", !GameGets(VirtualKey.CONTROL, VirtualKey.A));
        Shot("98d-select-all");
        GameGets(VirtualKey.CONTROL, VirtualKey.C);
        var lines = copied is [var all] ? all.Split('\n') : [];
        Ok(
            "select keys: and highlights everything",
            lines.Length >= 30 && lines[^1].EndsWith("number 29 of many") && lines.Contains("Hale Winter: number 0 of many"),
            $"{lines.Length} {lines.FirstOrDefault()} {lines.LastOrDefault()}"
        );

        Ok("select keys: Esc is ours", !GameGets(VirtualKey.ESCAPE));
        Ok("select keys: and lets go of it", GameGets(VirtualKey.CONTROL, VirtualKey.C) && copied.Count == 0, copied.Count);
        Ok("select keys: after that Esc is the game's", GameGets(VirtualKey.ESCAPE));
        Ok("select keys: and Ctrl+A", GameGets(VirtualKey.CONTROL, VirtualKey.A));

        select();
        ImGui.SetWindowFocus((string)null!);
        Frames(4);
        Ok("copy key: the game's away from the chat", GameGets(VirtualKey.CONTROL, VirtualKey.C) && copied.Count == 0, copied.Count);
        Ok("select keys: and Esc", GameGets(VirtualKey.ESCAPE));
        SelectKeys.StillDown = real;
        state.SetValue(null, before);
    }
}
