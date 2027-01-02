using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.GameFonts;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private static readonly GameFontFamilyAndSize[] Fonts =
    [
        GameFontFamilyAndSize.Axis96,
        GameFontFamilyAndSize.Axis12,
        GameFontFamilyAndSize.Axis14,
        GameFontFamilyAndSize.Axis18,
        GameFontFamilyAndSize.Axis36,
        GameFontFamilyAndSize.Jupiter16,
        GameFontFamilyAndSize.Jupiter23,
        GameFontFamilyAndSize.MiedingerMid14,
        GameFontFamilyAndSize.TrumpGothic23,
    ];

    // Goes by the pixels that end up on the screen, not by what a font says about its letters.
    private void TestFonts()
    {
        FillChat();
        SetSize(new Vector2(20, 20), new Vector2(560, 560));
        plugin.Window.Open(Convs.Home);
        Frames(4);
        Ink.Look = work => work();
        // Letters are in a picture of Dalamud's or in the game's own.
        foreach (var size in Fonts)
        {
            var all = Ink.Glyphs(Murmur.Svc.Data.GetFile(Ink.FileOf(size))!.Data).ToList();
            Vector2 Box(char c) => all.Find(g => g.Letter == c) is var g ? new Vector2(g.Width, g.Height) : default;
            foreach (var picture in new[] { new Vector2(2048, 2048), new Vector2(2048, 1024), new Vector2(4096, 4096) })
            foreach (var game in new[] { false, true })
            {
                var over = game ? new Vector2(1024, 1024) : picture;
                var found = Ink.Find(new Ink.Cut(new GameFontStyle(size).Family, Box('H') / over, Box('W') / over, picture));
                Ok(
                    $"fonts: {size} is known {(game ? "in the game's picture" : "in Dalamud's")}, {picture.X}x{picture.Y}",
                    found is not null && found.Find(g => g.Letter == 'H') == all.Find(g => g.Letter == 'H')
                );
            }
        }

        Try("NotoSans", null);
        if (comic is { } both)
        {
            Font.Instead = both;
            ImGui.GetIO().FontDefault = both.Main;
            plugin.Restyle();
            Try("ComicSans", null);
            Ok("fonts: Comic Sans has other letters too", Paint.Letters().Length > 0 && both.Main.FindGlyphNoFallback('ね') is not null);
        }

        foreach (var size in Fonts)
        {
            Ink.Family = new GameFontStyle(size).Family;
            var smaller = Fonts[Math.Max(0, Array.IndexOf(Fonts, size) - 1)];
            var small = size is GameFontFamilyAndSize.Axis96 || new GameFontStyle(smaller).Family != Ink.Family ? size : smaller;
            Font.Instead = (GameFonts.All[size], GameFonts.All[small]);
            // What windows are drawn with, as in the game.
            ImGui.GetIO().FontDefault = GameFonts.All[size];
            plugin.Restyle();
            Try(size.ToString(), size);
        }

        ImGui.GetIO().FontDefault = default;
        Font.Instead = null;
        Ink.Family = null;
        ImGui.GetIO().FontGlobalScale = 1;
        Frames(3);
    }

    // A tag's back goes by Lean, a pill's word is centred.
    private void Words(string name, float scale)
    {
        var off = new List<string>();
        alsoDraw = () =>
        {
            using var f = plugin.Fonts.Main.Push();
            var list = ImGui.GetForegroundDrawList();
            foreach (var word in new[] { "FC", "Party", "Say", "LS1", "Moonlit" })
            {
                Draw.Target = list;
                var (at, box) = (new Vector2(40), new Vector2(Draw.Size(word).X, MathF.Round(ImGui.GetFontSize() * 1.5f)));
                Vector2 Off(Action draw)
                {
                    list.PushClipRectFullScreen();
                    var from = list.IdxBuffer.Size;
                    draw();
                    var found = Paint.Middle(list, from, 60 + (int)(box.X * 1.5f), 60 + (int)(box.Y * 2));
                    list.PopClipRect();
                    return found - at - (box / 2);
                }

                var most = 0.7f + (0.5f * scale);
                var tag = Off(() => Draw.Text(at, 0xFFFFFFFF, word)).X - Draw.Lean(word);
                var pill = Off(() => Draw.Centred(at, box, 0xFFFFFFFF, word));
                Draw.Target = null;
                var tall = word.Contains('y') ? 0 : pill.Y;
                if (Math.Abs(tag) > most || Math.Abs(pill.X) > most || Math.Abs(tall) > most)
                    off.Add($"{word} tag {tag:0.0} pill {pill.X:0.0} {tall:0.0}");
            }
        };
        Frames(1);
        alsoDraw = null;
        Ok($"fonts: words in {name} at {scale:0%}", off.Count == 0, string.Join(", ", off));
    }

    // Whether tags and blocks have their letters in the middle, by the pixels of the chat itself.
    private void Backs(string name, float scale, float most)
    {
        var off = new List<string>();
        var seen = 0;
        foreach (var word in new[] { "Party", "Moonlit" })
        {
            if (Paint.Find(word) is not { Y: > 90 and < 480 } found)
                continue;
            seen++;
            var (x, y) = ((int)found.X, (int)found.Y + 4);
            var px = Paint.Pixels(W, H);
            Vector3 At(int across, int down) => px[(Math.Clamp(down, 0, H - 1) * W) + across];
            float Light(int across, int down) => Vector3.Dot(At(across, down), Vector3.One);
            // How far up and down from there it looks more like that than like what is behind it.
            (float Middle, float Tall) Middle(int across, int from, Vector3 behind)
            {
                var own = At(across, from);
                bool Same(int down) => Vector3.Distance(At(across, down), own) < Vector3.Distance(At(across, down), behind);
                var (up, low) = (from, from);
                while (up > 0 && Same(up - 1))
                    up--;
                while (low < H - 1 && Same(low + 1))
                    low++;
                return ((up + low + 1) / 2f, low + 1 - up);
            }

            var start = y + (int)(ImGui.GetFontSize() / 3);
            var (tagAt, blockAt) = (x - 2, x - 2 - (int)Draw.Px(5));
            var tag = Light(tagAt, start);
            var rows = Enumerable.Range(y - 4, (int)(ImGui.GetFontSize() * 1.3f)).ToList();
            var lit = rows.ConvertAll(r => Math.Clamp((Enumerable.Range(x, 6).Max(c => Light(c, r)) - tag) / (1.5f - tag), 0, 1));
            var (a, b) = (lit.FindIndex(v => v > 0.3f), lit.FindLastIndex(v => v > 0.3f));
            var letters = rows[0] + ((a + 1 - lit[a] + b + lit[b]) / 2);
            var inTag = letters - Middle(tagAt, start, At(blockAt, start)).Middle;
            var (middle, tall) = Middle(blockAt, start, At(x - (int)Draw.Px(9) - 2, start));
            // Not when there are more lines below it.
            var inBlock = tall < ImGui.GetFontSize() * 2 ? letters - middle : 0;
            if (Math.Abs(inTag) > most || Math.Abs(inBlock) > most)
                off.Add($"{word}: tag {inTag:0.00} block {inBlock:0.00}");
        }

        Ok(
            $"fonts: tags and blocks in {name} at {scale:0%}",
            (seen > 0 || ImGui.GetFontSize() > 30) && off.Count == 0,
            $"{seen} seen, " + string.Join(", ", off)
        );
    }

    private void SetSize(Vector2 at, Vector2 size)
    {
        ImGui.SetWindowPos(plugin.Window.WindowName, at);
        ImGui.SetWindowSize(plugin.Window.WindowName, size);
    }

    private void Try(string name, GameFontFamilyAndSize? size)
    {
        foreach (var scale in new[] { 1f, 1.25f, 1.4f, 2f })
        {
            ImGui.GetIO().FontGlobalScale = scale;
            var off = new List<string>();
            var tried = 0;
            // The test makes letters larger here, pixels and all. Dalamud draws them anew for the size.
            var most = 0.7f + (0.5f * scale);
            alsoDraw = () =>
            {
                using var f = plugin.Fonts.Main.Push();
                var list = ImGui.GetForegroundDrawList();
                Draw.Target = list;
                void Look(string what, bool down, Action<Vector2, Vector2> draw, float more = 1)
                {
                    var (at, box) = (new Vector2(40), new Vector2(MathF.Round(ImGui.GetFontSize() * 2)));
                    list.PushClipRectFullScreen();
                    var from = list.IdxBuffer.Size;
                    draw(at, box);
                    var found = Paint.Middle(list, from, 40 + (int)(box.X * 2), 40 + (int)(box.Y * 2));
                    list.PopClipRect();
                    var o = found - at - (box / 2);
                    tried++;
                    // Text goes on whole pixels.
                    if (Math.Abs(o.X) > most * more || (down && Math.Abs(o.Y) > most * more))
                        off.Add($"{what} {o.X:0.0} {o.Y:0.0}");
                }

                foreach (var c in "0123456789ABDEHKLMNRSTUVWXYZ")
                foreach (var little in new[] { false, true })
                    Look(c + (little ? " small" : ""), true, (at, box) => Draw.Centred(at, box, 0xFFFFFFFF, c.ToString(), little));
                foreach (var n in new[] { "1", "7", "11", "14", "20", "99" })
                    Look("number " + n, true, (at, box) => Draw.Count(at, box, 0, 0xFFFFFFFF, n));
                foreach (
                    var icon in new[] { FontAwesomeIcon.Home, FontAwesomeIcon.Globe, FontAwesomeIcon.UserFriends, FontAwesomeIcon.Bell }
                )
                    Look(
                        icon.ToString(),
                        true,
                        (at, box) => Draw.Icon(icon, at + (box / 2), 0xFFFFFFFF, Draw.Px(14)),
                        Math.Max(1, Draw.Px(14) / 17)
                    );
                Draw.Target = null;
                // Whatever is made to fit has its letters in the middle nearly to the pixel.
                foreach (var little in new[] { false, true })
                    for (var room = 14f; room < 40; room++)
                    {
                        using var s = little ? Draw.Small() : null;
                        var tall = Draw.Fit(room);
                        var low = Draw.Top(tall / 2) + Draw.Halfway("H") - (tall / 2);
                        if (tall - room is not (0 or 1) || Math.Abs(low) > 0.26f)
                            off.Add($"room of {room}{(little ? " small" : "")}: {low:0.00}");
                    }
            };
            Frames(1);
            alsoDraw = null;
            Ok(
                $"fonts: {name} at {scale:0%}",
                tried == 66 && off.Count == 0,
                $"{off.Count} of {tried}: " + string.Join(", ", off.Take(12))
            );
            Words(name, scale);
            if (scale is not (1 or 1.4f) || size is GameFontFamilyAndSize.Axis36)
                continue;
            Frames(6);
            Backs(name, scale, scale == 1 ? 0.55f : most);
            Shot($"{name}-{scale * 100:0}");
        }
    }
}
