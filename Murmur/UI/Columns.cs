using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Murmur.Core;

namespace Murmur.UI;

// Macros draw tables with wide spaces, padded by eye until they line up in the game's font. Any other font has letters of
// other widths, so what follows such a gap goes where the game's font would have it.
public static class Columns
{
    private const char Wide = '\u3000',
        First = '\uF800';
    private const int Steps = 0xF0;
    private const float Step = 1 / 16f;

    private static readonly Lazy<FdtReader?> Font = new(() =>
    {
        try
        {
            return Svc.Data.GetFile("common/font/AXIS_12.fdt") is { } f ? new FdtReader(f.Data) : null;
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "Could not read the game's font, so tables in macros may not line up");
            return null;
        }
    });

    public static byte[] Align(byte[] body)
    {
        // Not with links, colours or pictures in it, whose widths aren't known here.
        if (body.AsSpan().IndexOf("\u3000"u8) < 0 || body.AsSpan().IndexOf((byte)2) >= 0 || Font.Value is not { } font)
            return body;
        for (var i = 0; i < body.Length; i++)
            if (Emoji.Match(body.AsSpan(i), out _) > 0)
                return body;
        return Encoding.UTF8.GetBytes(Align(Encoding.UTF8.GetString(body), font, s => ImGui.CalcTextSize(s).X / ImGui.GetFontSize()));
    }

    // All widths are in parts of the letter size.
    private static string Align(string text, FdtReader font, Func<string, float> width)
    {
        var to = new StringBuilder(text.Length);
        var (there, here, space) = (0f, 0f, width(" "));
        for (var i = 0; i < text.Length; )
        {
            var from = i;
            var gap = Blank(text[i]);
            while (i < text.Length && Blank(text[i]) == gap)
                i++;
            var part = text[from..i];
            there += InGame(font, part);
            if (!gap || i == text.Length || !(part.Contains(Wide) || part.Length > 1))
            {
                to.Append(part);
                here += width(part);
                continue;
            }

            // The space in front ends a web address, and is where a line can break.
            to.Append(' ');
            here += space;
            // And one behind it, so that a line too long for the window goes on with a whole word.
            var after = there - here > space + Step;
            if (after)
                here += space;
            // Wide letters make a grid, and a hair beside it was meant to be on it.
            var goal = MathF.Abs(there - MathF.Round(there)) <= 0.1f ? MathF.Round(there) : there;
            var n = Math.Clamp((int)MathF.Round((goal - here) / Step), 0, Steps - 1);
            if (n > 0)
                to.Append((char)(First + n));
            here += n * Step;
            if (after)
                to.Append(' ');
        }

        return to.ToString();
    }

    // A row with several things next to each other, not just somebody's wide space between two words.
    public static bool IsRow(string text)
    {
        if (!text.Contains(Wide))
            return false;
        var gaps = 0;
        for (var i = 0; i < text.Length; i++)
            if (Blank(text[i]) && (i == 0 || !Blank(text[i - 1])) && (text[i] == Wide || (i + 1 < text.Length && Blank(text[i + 1]))))
                gaps++;
        return gaps > 1;
    }

    private static bool Blank(char c) => c is ' ' or Wide;

    private static float InGame(FdtReader font, string text)
    {
        var (all, one) = (0, font.FindGlyph(Wide)?.AdvanceWidth ?? 12);
        for (var i = 0; i < text.Length; i++)
            all += (font.FindGlyph(text[i])?.AdvanceWidth ?? one) + (i > 0 ? font.GetDistance(text[i - 1], text[i]) : 0);
        return all / (float)one;
    }

    // As much space as this many times the size of the letters, or a little less.
    public static string Space(float size)
    {
        var n = (int)(size / Step);
        var to = new StringBuilder();
        for (; n > 0; n -= Steps - 1)
            to.Append((char)(First + Math.Min(n, Steps - 1)));
        return to.ToString();
    }

    public static bool IsGap(char c) => c is > First and < (char)(First + Steps);

    public static SeStringReplacementEntity Gap(scoped in SeStringDrawState state, char c) =>
        new(
            3,
            new Vector2((c - First) * Step * state.FontSize, state.LineHeight),
            (scoped in SeStringDrawState _, int _, Vector2 _) => { }
        );
}
