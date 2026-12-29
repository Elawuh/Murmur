using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Store;

public sealed unsafe partial class WindowTests
{
    private void TestChosenWrap()
    {
        var (w, c, store) = (plugin.Window, plugin.Config, plugin.Store);
        var (layout, lineUp, points) = (c.Layout, c.LineUp, c.FontSizePt);
        store.Clear();
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 5));
        w.Open(Convs.Home);
        const string More =
            " so that it goes on for quite a while and has to continue on the next line and then on another one after that ";
        var view = w.GetType().GetField("stream", Any)!.GetValue(w)!;
        var chosen = view.GetType().GetField("chosen", Any)!;
        (XivChatType Type, string Name, string Text)[] all =
        [
            (XivChatType.Party, "Juno Farrow", "qa" + More + "za"),
            (XivChatType.Party, "Juno Farrow", "qb" + More + "zb"),
            (XivChatType.Say, "Wren Halloway", "qc" + More + "zc"),
            (XivChatType.Echo, "", "qd" + More + "zd"),
            (XivChatType.Say, "Hale Winter", "qe　　MT　　OT　　" + More + "ze"),
            (XivChatType.Say, "Miri Ashdown", "qf ♥ (smiles)" + More + "https://example.com/a/long/address/that/has/no/spaces zf"),
            (XivChatType.StandardEmote, "Corin Bly", "qg Corin Bly waves to somebody" + More + "zg"),
        ];
        var wrong = new List<string>();
        foreach (var rows in new[] { Murmur.Layout.Blocks, Murmur.Layout.Rows })
        foreach (var up in new[] { false, true })
        foreach (var (size, width) in new[] { (12f, 420f), (12f, 270f), (18f, 420f) })
        {
            (c.Layout, c.LineUp, c.FontSizePt) = (rows, up, size);
            plugin.Save();
            ImGui.SetWindowSize(w.WindowName, new Vector2(width, 550));
            foreach (var (type, name, text) in all)
            {
                store.Clear();
                Say(type, name, "before");
                Say(type, name, text);
                Say(type, name, "later");
                Frames(5);
                var m = store.Get(Convs.Home).LastOrDefault(x => x.Text.Contains(More.Trim()[..20])) ?? store.Get(Convs.Alerts)[^2];
                if (m.Conv == Convs.Alerts)
                    w.Open(Convs.Alerts);
                else
                    w.Open(Convs.Home);
                Frames(5);
                chosen.SetValue(view, new HashSet<ChatMessage> { m });
                Frames(3);
                var (top, low) = Lit(Murmur.UI.Theme.Alpha(plugin.Theme.Accent, 0.32f));
                var (first, last) = (Paint.Find(text[..2]), Paint.Find(text[^2..]));
                var tall = ImGui.GetFontSize();
                if (first is not { } a || last is not { } b || a.Y + 4 < top - 1 || b.Y + 12 > low || b.Y < top)
                {
                    wrong.Add($"{text[..2]} {rows} {up} {size} {width}: lit {top}-{low}, from {first} to {last}");
                    if (wrong.Count < 4)
                        Shot("wrong-" + wrong.Count);
                }
                chosen.SetValue(view, null);
            }
        }

        // Measured with one font and drawn with another, as while the right one still loads.
        store.Clear();
        w.Open(Convs.Home);
        Say(all[0].Type, all[0].Name, all[0].Text);
        Frames(4);
        float Tall()
        {
            var blocks = (System.Collections.IList)view.GetType().GetField("blocks", Any)!.GetValue(view)!;
            return ((Vector2)blocks[0]!.GetType().GetField("Size", Any)!.GetValue(blocks[0])!).Y;
        }

        var right = Tall();
        var one = ((System.Collections.IList)view.GetType().GetField("blocks", Any)!.GetValue(view)!)[0]!;
        one.GetType().GetField("Size", Any)!.SetValue(one, new Vector2(100, 20));
        Frames(3);
        var stale = Tall();
        var letters = typeof(Murmur.UI.Fonts).GetField("letters", Any | System.Reflection.BindingFlags.Static)!;
        letters.SetValue(null, (int)letters.GetValue(null)! + 1);
        Frames(3);
        Ok("choosing: measured again once the font is there", stale == 20 && Tall() == right, $"{right} {stale} {Tall()}");
        (c.Layout, c.LineUp, c.FontSizePt) = (Murmur.Layout.Blocks, true, 12);
        plugin.Save();
        store.Clear();
        ImGui.SetWindowSize(w.WindowName, new Vector2(420, 500));
        w.Open(Convs.Home);
        foreach (var (type, name, text) in all)
            Say(type, name, text);
        Frames(5);
        w.Pin(store.Get(Convs.Home).ToList());
        Frames(12);
        Shot("pinned-long");
        w.UnpinAll();
        Frames(3);
        w.Pin(store.Get(Convs.Home).Take(1).ToList());
        Frames(12);
        Shot("pinned-one");
        w.UnpinAll();
        Ok("choosing: all of a long message is lit", wrong.Count == 0, wrong.Count + "\n" + string.Join("\n", wrong.Take(12)));
        (c.Layout, c.LineUp, c.FontSizePt) = (layout, lineUp, points);
        plugin.Save();
        store.Clear();
        w.Open(Convs.Home);
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 220));
        ImGui.SetWindowSize(w.WindowName, new Vector2(400, 285));
        Frames(3);
    }

    private static (float Top, float Low) Lit(uint colour)
    {
        var dd = ImGui.GetDrawData();
        var (top, low) = (float.MaxValue, float.MinValue);
        for (var n = 0; n < dd.CmdListsCount; n++)
        {
            var list = dd.CmdLists[n];
            for (var i = 0; i < list->VtxBuffer.Size; i++)
                if (list->VtxBuffer.Data[i].Col == colour)
                    (top, low) = (Math.Min(top, list->VtxBuffer.Data[i].Pos.Y), Math.Max(low, list->VtxBuffer.Data[i].Pos.Y));
        }

        return (top, low);
    }
}
