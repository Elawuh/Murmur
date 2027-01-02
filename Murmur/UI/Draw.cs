using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Murmur.Text;

namespace Murmur.UI;

// Small drawing helpers. Sizes are given for 17 px text and grow with the font.
public static class Draw
{
    // The things that reach outside the game. Tests replace them, so they never touch the real browser or clipboard.
    public static Action<string> OpenLink = Dalamud.Utility.Util.OpenLink;
    public static Action<string> OpenFile = path =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    public static Action<string> ShowFile = path => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"").Dispose();
    public static Action<string> Copy = s => ImGui.SetClipboardText(s);
    public static Func<string> Paste = () => ImGui.GetClipboardText();
    public static Action<string> OpenInstaller = name =>
        Svc.Interface.OpenPluginInstallerTo(PluginInstallerOpenKind.InstalledPlugins, name);
    public static System.Action OpenUpdates = () =>
        Svc.Interface.OpenPluginInstallerTo(PluginInstallerOpenKind.UpdateablePlugins, "Murmur");
    public static ImDrawListPtr? Target;
    public static IFontHandle? SmallFont;
    public static Func<int, IFontHandle>? IconFont;
    public static Func<char, uint> BarColour = _ => 0xFF808080;

    public static ImDrawListPtr List => Target ?? ImGui.GetWindowDrawList();

    public static float Scale => ImGui.GetFontSize() / 17f;

    public static float Px(float v) => MathF.Round(v * Scale);

    // For a window's own size and limits, which Dalamud multiplies by its scale again.
    public static Vector2 WindowSize(float x, float y) => new Vector2(x, y) * Scale / Math.Max(0.1f, ImGuiHelpers.GlobalScale);

    public static void Text(Vector2 at, uint colour, string text, bool small = false)
    {
        if (text.Length == 0)
            return;
        using var f = small ? Small() : null;
        if (!HasBar(text))
        {
            List.AddText(Round(at), colour, text);
            return;
        }
        var from = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && !Names.Mask.IsBar(text[i]))
                continue;
            if (i > from)
            {
                List.AddText(Round(at), colour, text[from..i]);
                at.X += ImGui.CalcTextSize(text[from..i]).X;
            }

            if (i == text.Length)
                break;
            var (min, max) = Letter('H');
            Bar(
                List,
                new Vector2(at.X, at.Y + ((min.Y + max.Y) / 2)),
                ImGui.GetFontSize(),
                Theme.Alpha(BarColour(text[i]), (colour >> 24) / 255f)
            );
            at.X += BarWidth(ImGui.GetFontSize());
            from = i + 1;
        }
    }

    private static bool HasBar(string text) => text.AsSpan().ContainsAnyInRange('\uF100', '\uF6FF');

    public static float BarWidth(float font) => MathF.Round(font * 3.6f);

    public static void Bar(ImDrawListPtr dl, Vector2 left, float font, uint colour)
    {
        var tall = MathF.Round(font * 0.76f);
        var from = Round(left + new Vector2(1, -tall / 2));
        dl.AddRectFilled(from, from + new Vector2(BarWidth(font) - 2, tall), colour, MathF.Round(font * 0.2f));
    }

    private static float Width(string text)
    {
        if (!HasBar(text))
            return ImGui.CalcTextSize(text).X;
        var n = text.Count(Names.Mask.IsBar);
        return (n * BarWidth(ImGui.GetFontSize())) + ImGui.CalcTextSize(string.Concat(text.Where(c => !Names.Mask.IsBar(c)))).X;
    }

    public static void Words(string text, uint? colour = null)
    {
        var at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(Size(text));
        Text(at, colour ?? ImGui.GetColorU32(ImGuiCol.Text), text);
    }

    public static void Wrapped(string text, uint colour, float width, bool small = false)
    {
        using var f = small ? Small() : null;
        if (HasBar(text))
        {
            Words(text, colour);
            return;
        }

        using var wrap = ImRaii.TextWrapPos(ImGui.GetCursorPosX() + width);
        using var c = ImRaii.PushColor(ImGuiCol.Text, colour);
        ImGui.TextUnformatted(text);
    }

    public static bool Option(
        string text,
        string id,
        bool on = false,
        ImGuiSelectableFlags flags = ImGuiSelectableFlags.None,
        Vector2 size = default
    )
    {
        if (!HasBar(text))
            return ImGui.Selectable($"{text}##{id}", on, flags, size);
        var at = ImGui.GetCursorScreenPos();
        var hit = ImGui.Selectable("##" + id, on, flags, new Vector2(Math.Max(size.X, Size(text).X), size.Y));
        Text(at, ImGui.GetColorU32(ImGuiCol.Text), text);
        return hit;
    }

    // Between two groups in a menu. From is where the first one starts, and none is drawn for an empty one.
    public static void MenuLine(ref float from)
    {
        if (ImGui.GetCursorPosY() > from)
            ImGui.Separator();
        from = ImGui.GetCursorPosY();
    }

    public static Vector2 Size(string text, bool small = false)
    {
        using var f = small ? Small() : null;
        return HasBar(text) ? new Vector2(Width(text), ImGui.GetTextLineHeight()) : ImGui.CalcTextSize(text);
    }

    public static IDisposable? Small() => SmallFont is { Available: true } s ? s.Push() : null;

    // Hebrew and Arabic, to fit where it is measured with these.
    public static byte[] RightToLeft(byte[] text, SeStringDrawParams p) =>
        Murmur.Text.RightToLeft.Lay(
            text,
            p.WrapWidth!.Value - 1,
            s =>
                s is [(byte)' ']
                    ? ImGui.CalcTextSize(" ").X
                    : ImGuiHelpers.SeStringWrapped(s, p with { WrapWidth = float.MaxValue }).Size.X,
            w => Columns.Space(w / ImGui.GetFontSize())
        );

    // What someone wrote, which can be in Hebrew or Arabic.
    public static string FitMessage(string text, float width) =>
        Bidi.Any(text) ? Bidi.Show(Fit(Bidi.Shaped(text), width)) : Fit(text, width);

    public static string Fit(string text, float width, bool small = false)
    {
        using var f = small ? Small() : null;
        if (Width(text) <= width)
            return text;
        int lo = 0,
            hi = text.Length;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (Width(text[..mid] + "…") <= width)
                lo = mid;
            else
                hi = mid - 1;
        }

        if (lo > 0 && char.IsHighSurrogate(text[lo - 1]))
            lo--;
        return lo > 0 ? text[..lo].TrimEnd() + "…" : "";
    }

    // Where in its line a letter is.
    private static (Vector2 Min, Vector2 Max) Shape(ImFontPtr font, char c)
    {
        var (min, max) = Box(font, c);
        var ink = Ink.Of(font, c);
        return (min + ((max - min) * new Vector2(ink.X, ink.Y)), min + ((max - min) * new Vector2(ink.Z, ink.W)));
    }

    public static unsafe (Vector2 Min, Vector2 Max) Box(ImFontPtr font, char c)
    {
        // Dalamud's fonts keep more in this record than the ImGui bindings know, so read it as Dalamud does.
        var g = (ImGuiHelpers.ImFontGlyphReal*)font.FindGlyph(c);
        return g == null ? default : (new Vector2(g->X0, g->Y0), new Vector2(g->X1, g->Y1));
    }

    // A letter as it is drawn now. With another scale in Dalamud's settings that isn't the size its font was made in.
    private static (Vector2 Min, Vector2 Max) Letter(char c)
    {
        var font = ImGui.GetFont();
        var (min, max) = Shape(font, c);
        var scale = ImGui.GetFontSize() / font.FontSize;
        return (min * scale, max * scale);
    }

    // How far the letters of a line are below its middle.
    public static float Low() => -Top(ImGui.GetTextLineHeight() / 2);

    // Where the letters of a line stand.
    public static float Foot(bool small = false)
    {
        using var f = small ? Small() : null;
        return Letter('H').Max.Y;
    }

    // Where a line starts for its letters to have their middle here. The line itself has more room above them than below.
    public static float Top(float middle, bool small = false)
    {
        using var f = small ? Small() : null;
        var (min, max) = Letter('H');
        return MathF.Floor(middle - ((min.Y + max.Y) / 2) + 0.5f);
    }

    // How tall something should be for a line to be in the middle of it. Letters only go on whole pixels, so an even
    // room around an odd letter leaves it half a pixel off.
    public static float Fit(float tall, bool small = false)
    {
        using var f = small ? Small() : null;
        var middle = Halfway("H");
        tall = MathF.Round(tall);
        return Off(tall + 1) + 0.01f < Off(tall) ? tall + 1 : tall;

        float Off(float t) => Math.Abs((t / 2) - middle - MathF.Round((t / 2) - middle));
    }

    // How far right of its middle the letters of a text are, which have a little more room before them than after.
    public static float Lean(string text) => text.Length == 0 ? 0 : Middle(text).X - (Size(text).X / 2);

    // A letter or a number in the middle of a box, going by its shape.
    public static void Centred(Vector2 at, Vector2 box, uint colour, string text, bool small = false)
    {
        if (text.Length == 0)
            return;
        using var f = small ? Small() : null;
        Text(at + (box / 2) - Middle(text), colour, text);
    }

    // A number on a round back. Text only goes on whole pixels, so the back moves to where the number ends up.
    public static void Count(Vector2 at, Vector2 box, uint back, uint colour, string text)
    {
        using var f = Small();
        var middle = Middle(text);
        var spot = Round(at + (box / 2) - middle);
        var from = spot + middle - (box / 2);
        List.AddRectFilled(from, from + box, back, box.Y / 2);
        Text(spot, colour, text);
    }

    private static Vector2 Middle(string text)
    {
        var across = Letter(text[0]).Min.X + Letter(text[^1]).Max.X;
        for (var i = 0; i < text.Length - 1; i++)
            across += Advance(text[i]);
        if (text.AsSpan().ContainsAnyExceptInRange('0', '9'))
            return new Vector2(across / 2, Halfway("H"));
        // All at one height, except in fonts where some numbers stand lower than others.
        var (usual, own) = (Halfway("0"), Halfway(text));
        return new Vector2(across / 2, Math.Abs(own - usual) < 1 ? usual : own);

        // Measuring the text would round it up to whole pixels.
        static unsafe float Advance(char c)
        {
            var font = ImGui.GetFont();
            var g = (ImGuiHelpers.ImFontGlyphReal*)font.FindGlyph(c);
            return g == null ? 0 : g->AdvanceX * ImGui.GetFontSize() / font.FontSize;
        }
    }

    public static float Halfway(string text)
    {
        var (top, bottom) = (float.MaxValue, float.MinValue);
        foreach (var c in text)
        {
            var (min, max) = Letter(c);
            (top, bottom) = (Math.Min(top, min.Y), Math.Max(bottom, max.Y));
        }

        return (top + bottom) / 2;
    }

    public static void Icon(FontAwesomeIcon icon, Vector2 centre, uint colour, float px, ImDrawListPtr? on = null)
    {
        using var f = IconFontOf(ref px);
        var s = icon.ToIconString();
        (on ?? List).AddText(ImGui.GetFont(), px, IconAt(s[0], centre, px, out _), colour, s);
    }

    // For an icon in several colours: the parts are cut from it, given its exact middle and size.
    public static void Icon(
        FontAwesomeIcon icon,
        Vector2 centre,
        float px,
        Func<Vector2, float, List<(Vector4 Part, bool First)>> parts,
        uint first,
        uint second
    )
    {
        using var f = IconFontOf(ref px);
        var s = icon.ToIconString();
        var at = IconAt(s[0], centre, px, out var middle);
        foreach (var (part, isFirst) in parts(middle, px))
            List.AddText(ImGui.GetFont(), px, at, isFirst ? first : second, s, 0, in part);
    }

    private static IDisposable IconFontOf(ref float px)
    {
        px = MathF.Round(px);
        return IconFont?.Invoke((int)px) is { Available: true } own ? own.Push() : Svc.Interface.UiBuilder.IconFontFixedWidthHandle.Push();
    }

    private static Vector2 IconAt(char icon, Vector2 centre, float px, out Vector2 middle)
    {
        var (min, max) = Letter(icon);
        var offset = (min + max) / 2 * (px / ImGui.GetFontSize());
        var at = Round(centre - offset);
        middle = at + offset;
        return at;
    }

    public static bool IconButton(
        string id,
        FontAwesomeIcon icon,
        string name,
        float side,
        float iconPx,
        uint colour,
        uint hover,
        float alpha = 1,
        string more = ""
    )
    {
        var at = ImGui.GetCursorScreenPos();
        var hit = ImGui.InvisibleButton(id, new Vector2(side));
        if (ImGui.IsItemHovered())
        {
            List.AddRectFilled(at, at + new Vector2(side), Theme.Alpha(hover, alpha), side * 0.28f);
            Tip(name + more);
        }

        Icon(icon, at + new Vector2(side / 2), Theme.Alpha(colour, alpha), iconPx);
        return hit;
    }

    public static void Tip(string text, Action? more = null)
    {
        using var pad = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(Px(8), Px(6)));
        Screens.TipInGame();
        ImGui.BeginTooltip();
        if (HasBar(text))
            foreach (var line in text.Split('\n'))
                Words(line);
        else if (text.Length > 0)
            ImGui.TextUnformatted(text);
        more?.Invoke();
        ImGui.EndTooltip();
    }

    public static void GameIcon(uint icon, Vector2 at, Vector2 box, float alpha = 1)
    {
        if (
            !Svc.Textures.TryGetFromGameIcon(new Dalamud.Interface.Textures.GameIconLookup(icon), out var found)
            || found.GetWrapOrDefault() is not { } tex
        )
            return;
        var size = new Vector2(tex.Width, tex.Height);
        size *= Math.Min(box.X / size.X, box.Y / size.Y);
        var from = Round(at + ((box - size) / 2));
        List.AddImage(tex.Handle, from, from + size, Vector2.Zero, Vector2.One, Theme.Alpha(0xFFFFFFFF, alpha));
    }

    // Always up from the middle. The usual way goes to the even number, so things would shift when a window moves by one.
    // Inside the edge, where a small window doesn't cut it off.
    public static void Outline(Vector2 from, Vector2 to, uint colour, float round)
    {
        var thick = Math.Max(1, Px(1.5f));
        var half = new Vector2(thick / 2);
        List.AddRect(from + half, to - half, colour, round - half.X, ImDrawFlags.None, thick);
    }

    public static Vector2 Round(Vector2 v) => new(MathF.Floor(v.X + 0.5f), MathF.Floor(v.Y + 0.5f));
}
