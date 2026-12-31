using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // A line may only end early when the next word didn't fit on it.
    private void TestLineBreaks()
    {
        var (w, c, store) = (plugin.Window, plugin.Config, plugin.Store);
        var layout = c.Layout;
        w.Open(Convs.Home);
        const string Text = "i read that as \"did you being me back girls\" and *waves at the lot of them* (so there) we go";
        var early = new List<string>();
        var (looked, broken) = (0, 0);
        foreach (var rows in new[] { Murmur.Layout.Blocks, Murmur.Layout.Rows })
        {
            c.Layout = rows;
            plugin.Save();
            store.Clear();
            Say(XivChatType.Say, "Sela Marsh", Text);
            Say(XivChatType.Party, "Juno Farrow", Text + " :fox: and that was that");
            Say(XivChatType.Say, "Sela Marsh", "i read that as \"did you being me back girls\"");
            Say(XivChatType.Party, "Sela Marsh", "i read that as \"did you being me back girls\"");
            Say(XivChatType.Say, "Hale Winter", "*waves* i read that as (did you being me back girls)");
            Say(
                XivChatType.Say,
                "Miri Ashdown",
                "see https://example.com/page or tell me \"did you being https://example.com/page girls\" back"
            );
            Frames(4);
            alsoDraw = Look;
            Frames(1);
            alsoDraw = null;
        }

        Console.WriteLine($"window checks: {looked} looked at, {broken} breaks, {early.Count} too early");
        Ok("line breaks: none too early", early.Count == 0 && broken > 1000, $"{early.Count}: " + string.Join("\n FAIL ", early.Take(40)));
        store.Clear();
        for (var i = 0; i < 120; i++)
            Say(XivChatType.Say, $"{(char)('A' + (i % 26))}{(char)('a' + (i / 5))} Marsh", "good evening");
        Frames(4);
        var laid = 0;
        Laid();
        Ok("line breaks: no colour is taken for Hebrew", laid == 0, laid);
        c.Layout = layout;
        plugin.Save();
        store.Clear();
        Frames(4);

        // The numbers of some colours look like Hebrew or Arabic, whose lines are made in another way.
        void Laid()
        {
            var view = w.GetType().GetField("stream", Any)!.GetValue(w)!;
            foreach (var b in (System.Collections.IEnumerable)view.GetType().GetField("blocks", Any)!.GetValue(view)!)
            foreach (var l in (System.Collections.IEnumerable)b.GetType().GetField("Lines", Any)!.GetValue(b)!)
                laid += l.GetType().GetField("written", Any)!.GetValue(l) is null ? 0 : 1;
        }

        void Look()
        {
            var view = w.GetType().GetField("stream", Any)!.GetValue(w)!;
            var blocks = (System.Collections.IEnumerable)view.GetType().GetField("blocks", Any)!.GetValue(view)!;
            foreach (var b in blocks)
            foreach (var l in (System.Collections.IEnumerable)b.GetType().GetField("Lines", Any)!.GetValue(b)!)
            {
                var bytes = (byte[])(
                    l.GetType().GetField("Bytes", Any)?.GetValue(l) ?? l.GetType().GetProperty("Bytes", Any)!.GetValue(l)!
                );
                foreach (var size in new[] { 16f, 17.3f, 21.3333f })
                    for (var width = 120f; width < 640; width += 1.1f)
                    {
                        var p = new SeStringDrawParams
                        {
                            Font = ImGui.GetFont(),
                            FontSize = size,
                            WrapWidth = width,
                            LineHeight = 1.18f,
                            GetEntity = plugin.EmojiArt.Entities,
                        };
                        var cells = Letters.Read(bytes, p, new Letters.Look(0, 0, size, width), () => { }).Cells;
                        looked++;
                        for (var i = 1; i < cells.Count; i++)
                        {
                            if (cells[i].Row <= cells[i - 1].Row || cells[i].Text == " ")
                                continue;
                            broken++;
                            var end = i;
                            while (end + 1 < cells.Count && cells[end + 1].Text != " " && cells[end + 1].Row == cells[i].Row)
                                end++;
                            var needs = cells[i - 1].To + cells[end].To - cells[i].From;
                            if (needs < width - (size / 2))
                                early.Add(
                                    $"{c.Layout} {size} {width:0.0}: {string.Concat(cells.Take(i).Select(x => x.Text))[^Math.Min(i, 25)..]}|{string.Concat(cells.Skip(i).Take(12).Select(x => x.Text))} ({needs:0.0})"
                                );
                        }
                    }
            }
        }
    }
}
