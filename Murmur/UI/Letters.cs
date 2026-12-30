using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using Murmur.Core;
using Murmur.Text;

namespace Murmur.UI;

// Where each letter of a line is, for selecting text with the mouse.
public sealed unsafe class Letters
{
    // One letter or picture, and what it is when copied.
    public readonly record struct Cell(string Text, float From, float To, int Row);

    public readonly record struct Look(nint Font, int Fonts, float Size, float Wrap);

    public required Look Of { get; init; }
    public required List<Cell> Cells { get; init; }

    // Where the name in front ends. 0 without one.
    public required int Name { get; init; }
    public required float RowHeight { get; init; }

    private readonly record struct Glyph(float From, float To, int Row, Vector2 Uv);

    // The line is drawn once more, to where nobody sees it. What comes out of that tells where its letters are.
    public static Letters Read(ReadOnlySpan<byte> bytes, SeStringDrawParams p, Look look, Action drawn)
    {
        var (texts, name) = Split(bytes);
        var row = MathF.Round(p.LineHeight!.Value * p.FontSize!.Value);
        var font = ImGui.GetFont();
        var glyphs = new List<Glyph>();
        var ends = new Dictionary<int, float>();
        var dl = ImGui.ImDrawList(ImGui.GetDrawListSharedData());
        try
        {
            dl._ResetForNewFrame();
            dl.PushTextureID(ImGui.GetWindowDrawList().Handle->CmdHeader.TextureId);
            dl.PushClipRect(new Vector2(-10000), new Vector2(10000));
            var target = Draw.Target;
            Draw.Target = dl;
            try
            {
                ImGuiHelpers.SeStringWrapped(
                    bytes,
                    p with
                    {
                        Opacity = 1,
                        TargetDrawList = dl,
                        Font = font,
                        FontSize = p.FontSize,
                        ScreenOffset = Vector2.Zero,
                    }
                );
                drawn();
            }
            finally
            {
                Draw.Target = target;
            }

            // A letter is two triangles, which both start in its upper left corner.
            ref var commands = ref dl.CmdBuffer;
            for (var c = 0; c < commands.Size; c++)
            {
                var (command, was) = (commands.Data[c], uint.MaxValue);
                for (var e = 0u; e + 2 < command.ElemCount; e += 3)
                {
                    var order = dl.IdxBuffer.Data + command.IdxOffset + e;
                    var first = order[0] + command.VtxOffset;
                    if (first == was)
                        continue;
                    was = first;
                    var (a, b) = (dl.VtxBuffer.Data[first], dl.VtxBuffer.Data[order[2] + command.VtxOffset]);
                    var at = (int)MathF.Floor((a.Pos.Y + b.Pos.Y) / 2 / row);
                    glyphs.Add(new Glyph(a.Pos.X, b.Pos.X, at, a.Uv));
                    ends[at] = Math.Max(ends.GetValueOrDefault(at), b.Pos.X);
                }
            }
        }
        finally
        {
            dl.Destroy();
        }

        return new Letters
        {
            Of = look,
            Cells = Place(texts, glyphs, ends, font),
            Name = name,
            RowHeight = row,
        };
    }

    // From the end, as outlines and shadows come first in the list. Not every text has a letter in it: spaces have none,
    // and pictures come from somewhere else.
    private static List<Cell> Place(List<string> texts, List<Glyph> glyphs, Dictionary<int, float> ends, ImFontPtr font)
    {
        var wanted = texts.ConvertAll(t => UvOf(font, t));
        var spots = new Glyph?[texts.Count];
        var g = glyphs.Count - 1;
        for (var i = texts.Count - 1; i >= 0 && g >= 0; i--)
        {
            if (wanted[i] is not { } uv)
                continue;
            while (g >= 0 && glyphs[g].Uv != uv && !Comes(glyphs[g].Uv, i))
                g--;
            if (g >= 0 && glyphs[g].Uv == uv)
                spots[i] = glyphs[g--];
        }

        bool Comes(Vector2 uv, int before)
        {
            for (var i = before - 1; i >= Math.Max(0, before - 40); i--)
                if (wanted[i] == uv)
                    return true;
            return false;
        }

        var cells = new List<Cell>(texts.Count);
        var (x, row) = (0f, 0);
        for (var i = 0; i < texts.Count; i++)
        {
            if (spots[i] is { } spot)
            {
                cells.Add(new Cell(texts[i], spot.From, spot.To, spot.Row));
                (x, row) = (spot.To, spot.Row);
                continue;
            }

            // Whatever is between two letters fills the room between them.
            var next = Array.FindIndex(spots, i, s => s is not null);
            var many = (next < 0 ? texts.Count : next) - i;
            var to = next >= 0 && spots[next]!.Value.Row == row ? spots[next]!.Value.From : Math.Max(x, ends.GetValueOrDefault(row));
            var wide = Math.Max(0, to - x) / many;
            for (var n = 0; n < many; n++)
                cells.Add(new Cell(texts[i + n], x + (n * wide), x + ((n + 1) * wide), row));
            i += many - 1;
            x = to;
        }

        return cells;
    }

    private static Vector2? UvOf(ImFontPtr font, string text)
    {
        if (text.Length != 1 || char.IsWhiteSpace(text[0]))
            return null;
        var g = (ImGuiHelpers.ImFontGlyphReal*)font.FindGlyph(text[0]);
        return g == null ? null : new Vector2(g->U0, g->V0);
    }

    private static (List<string> Texts, int Name) Split(ReadOnlySpan<byte> bytes)
    {
        var texts = new List<string>();
        var (name, inName) = (0, false);
        foreach (var p in new ReadOnlySeStringSpan(bytes))
        {
            if (p.Type == ReadOnlySePayloadType.Text)
            {
                Add(p.Body);
                continue;
            }

            if (p.Type != ReadOnlySePayloadType.Macro)
                continue;
            switch (p.MacroCode)
            {
                case MacroCode.Link:
                    if (inName)
                        (name, inName) = (texts.Count, false);
                    else
                        inName = p.TryGetExpression(out var kind) && kind.TryGetUInt(out var k) && k == (uint)MessageText.SenderLink;
                    break;
                case MacroCode.NewLine:
                    texts.Add("\n");
                    break;
                case MacroCode.NonBreakingSpace:
                    texts.Add(" ");
                    break;
                case MacroCode.Hyphen:
                    texts.Add("-");
                    break;
            }
        }

        return (texts, name);

        void Add(ReadOnlySpan<byte> text)
        {
            while (!text.IsEmpty)
            {
                var n = Emoji.Match(text, out _);
                if (n > 0)
                {
                    texts.Add(Encoding.UTF8.GetString(text[..n]));
                    text = text[n..];
                    continue;
                }

                Rune.DecodeFromUtf8(text, out var rune, out n);
                texts.Add(Shown(rune));
                text = text[n..];
            }
        }
    }

    // The marks beside a name and what holds columns apart aren't text to anyone else.
    private static string Shown(Rune r)
    {
        if (!r.IsBmp)
            return r.ToString();
        var c = (char)r.Value;
        return Names.Mask.IsBar(c) ? "(hidden)"
            : Columns.IsGap(c) ? " "
            : c is >= '\uF700' and <= '\uF8FF' or (>= '\u200B' and <= '\u200F') or (>= '\u2028' and <= '\u202E') ? ""
            : r.ToString();
    }

    // The place between two letters that is nearest.
    public int Nearest(Vector2 at)
    {
        if (Cells.Count == 0)
            return 0;
        var row = Math.Clamp((int)MathF.Floor(at.Y / RowHeight), 0, Cells.Max(c => c.Row));
        var last = 0;
        for (var i = 0; i < Cells.Count; i++)
        {
            if (Cells[i].Row > row)
                break;
            if (Cells[i].Row == row && at.X < (Cells[i].From + Cells[i].To) / 2)
                return i;
            last = i + 1;
        }

        return last;
    }

    // The word that is there.
    public (int From, int To) Word(Vector2 at)
    {
        var row = (int)MathF.Floor(at.Y / RowHeight);
        // There is a little room between letters.
        float Away(Cell c) => Math.Max(0, Math.Max(c.From - at.X, at.X - c.To));
        var on = Enumerable.Range(0, Cells.Count).Where(i => Cells[i].Row == row).OrderBy(i => Away(Cells[i])).FirstOrDefault(-1);
        if (on < 0 || Away(Cells[on]) > 3 || !Part(on))
            return (0, 0);
        var (from, to) = (on, on + 1);
        while (from > 0 && Part(from - 1))
            from--;
        while (to < Cells.Count && Part(to))
            to++;
        return (from, to);

        bool Part(int i) => Cells[i].Text.Length > 0 && !char.IsWhiteSpace(Cells[i].Text[0]);
    }

    public string Text(int from, int to, bool said)
    {
        (from, to) = (Math.Clamp(from, 0, Cells.Count), Math.Clamp(to, 0, Cells.Count));
        if (!said || from >= Name || to <= Name)
            return Tidy(from, to);
        var (name, rest) = (Tidy(from, Name), Tidy(Name, to));
        return rest.Length == 0 ? name : $"{name}: {rest}";
    }

    private string Tidy(int from, int to)
    {
        var sb = new StringBuilder();
        for (var i = from; i < to; i++)
            if (Cells[i].Text is not " " || sb.Length == 0 || sb[^1] != ' ')
                sb.Append(Cells[i].Text);
        return sb.ToString().Trim();
    }
}
