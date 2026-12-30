using System.Text;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestSymbols()
    {
        var w = plugin.Window;
        w.Open(Murmur.Core.Convs.Home);
        w.Input.SetTarget(Target.Say);
        w.Input.Focus();
        Frames(4);
        var picker = (Picker)w.Input.GetType().GetField("picker", Any)!.GetValue(w.Input)!;
        var tab = picker.GetType().GetField("tab", Any)!;
        Clear();
        Type("a");
        tab.SetValue(picker, 5);
        picker.Open();
        Frames(8);
        Shot("80d-symbols-tab");
        var letters = LineOf("Heartsandstars");
        ClickOn(letters.X + 14, letters.Y + 34);
        Frames(3);
        Ok("symbols: go into a message too", Text() == "a" + '♥', Text());
        Press(ImGuiKey.Escape);
        picker.Open();
        Frames(8);
        Type("club");
        Frames(3);
        Shot("80g-club");
        Ok(
            "symbols: one only the extra letters have is there too",
            Paint.Letters() is var p && p.Contains('♧') && p.Contains('♣'),
            Paint.Letters()
        );
        var signs = Symbols.Written.SelectMany(g => g.All).Select(s => s.Sign).ToList();
        var font = FontSigns();
        Ok(
            "symbols: the game's own font has them all",
            signs.TrueForAll(font.Contains),
            string.Join(" ", signs.Where(s => !font.Contains(s)))
        );
        var noto = ImGui.GetFont();
        var blank = signs.Where(s => noto.FindGlyphNoFallback(s[0]) == null).ToList();
        Ok("symbols: and all can be drawn", blank.Count == 0, string.Join(" ", blank));
        Ok("symbols: none is sent as an emoji name", signs.TrueForAll(s => Emoji.ToShortcodes(s) == s));
        Ok("symbols: none twice", signs.Distinct().Count() == signs.Count);
        Press(ImGuiKey.Escape);
        tab.SetValue(picker, 0);
        plugin.Config.EmojiKept.Add("pizza");
        Clear();
        Type(":pi");
        Frames(4);
        Shot("80l-kept-first");
        Ok("favourites: first in the suggestions", Items()[0] is { Detail: ":pizza:", Kept: true } && Items().Count > 3, Items()[0].Detail);
        plugin.Config.EmojiKept.Clear();
        Clear();
        Frames(3);
    }

    private void TestChannelColours()
    {
        var t = plugin.Theme;
        var three = new[] { Target.Say, new Target(Chan.Yell), new Target(Chan.Shout) }.Select(t.Colour).ToList();
        Ok("channels: Say, Yell and Shout have their own colours", three.Distinct().Count() == 3, string.Join(" ", three));
        var at = LineOf("Say");
        ClickOn(at.X + 6, at.Y + 6);
        Frames(4);
        Shot("80e-channels");
        Press(ImGuiKey.Escape);
        Frames(3);
    }

    private static HashSet<string> FontSigns()
    {
        var d = Murmur.Svc.Data.GetFile("common/font/AXIS_12.fdt")!.Data;
        return Enumerable
            .Range(0, BitConverter.ToInt32(d, 0x24))
            .Select(i => d.AsSpan(0x40 + (i * 16), 4).ToArray().Reverse().SkipWhile(b => b == 0).ToArray())
            .Select(Encoding.UTF8.GetString)
            .ToHashSet();
    }
}
