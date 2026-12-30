using System.Text;
using Lumina.Text.Expressions;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;

namespace Murmur.Text;

public readonly record struct Doer(string Name, bool Woman = false);

// What the game writes when somebody does an emote to you. Its own way of filling in the names only knows the last emote
// that was in chat, so it is done here for the few things these lines use.
public static class EmoteText
{
    private const uint You = 1,
        From = 2,
        To = 3;

    // Among the numbers: whether the one who does it is a woman, for his or her.
    private const uint Woman = 5;

    // Nothing when there is something in it that isn't known here.
    public static string? AtYou(ReadOnlySeString line, Doer from, string you)
    {
        var text = new StringBuilder();
        return Write(text, line.AsSpan(), from, you) && text.Length > 0 ? text.ToString() : null;
    }

    private static bool Write(StringBuilder to, ReadOnlySeStringSpan line, Doer from, string you)
    {
        foreach (var p in line)
        {
            if (p.Type == ReadOnlySePayloadType.Text)
            {
                to.Append(Encoding.UTF8.GetString(p.Body));
                continue;
            }

            if (p.Type != ReadOnlySePayloadType.Macro)
                return false;
            switch (p.MacroCode)
            {
                case MacroCode.If when p.TryGetExpression(out var test, out var yes, out var no):
                    if (Is(test, from, you) is not { } met || !Write(to, met ? yes : no, from, you))
                        return false;
                    break;
                case MacroCode.String when p.TryGetExpression(out var what):
                    if (!Write(to, what, from, you))
                        return false;
                    break;
                case MacroCode.Head when p.TryGetExpression(out var what):
                    var at = to.Length;
                    if (!Write(to, what, from, you))
                        return false;
                    if (to.Length > at)
                        to[at] = char.ToUpperInvariant(to[at]);
                    break;
                case MacroCode.Switch:
                    if (!Choose(to, p, from, you))
                        return false;
                    break;
                // Slanted words, and what French puts in front of some names, which is nothing for players.
                case MacroCode.SoftHyphen or MacroCode.Italic or MacroCode.Sheet:
                    break;
                case MacroCode.NonBreakingSpace:
                    to.Append(' ');
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    // The first says which of the others it is.
    private static bool Choose(StringBuilder to, ReadOnlySePayloadSpan all, Doer from, string you)
    {
        var n = -1L;
        foreach (var e in all)
        {
            if (n < 0)
            {
                if (!e.TryGetUInt(out var first) || first == 0)
                    return false;
                n = first;
            }
            else if (--n == 0)
                return Write(to, e, from, you);
        }

        return false;
    }

    private static bool Write(StringBuilder to, ReadOnlySeExpressionSpan what, Doer from, string you)
    {
        if (what.TryGetString(out var line))
            return Write(to, line, from, you);
        if (Name(what, from, you) is not { } name)
            return false;
        to.Append(name);
        return true;
    }

    private static string? Name(ReadOnlySeExpressionSpan what, Doer from, string you) =>
        what.TryGetParameterExpression(out var kind, out var which)
        && (ExpressionType)kind == ExpressionType.GlobalString
        && which.TryGetUInt(out var n)
            ? n switch
            {
                You or To => you,
                From => from.Name,
                _ => null,
            }
            : null;

    private static bool? Is(ReadOnlySeExpressionSpan test, Doer from, string you)
    {
        if (test.TryGetBinaryExpression(out var kind, out var a, out var b))
            return a.TryGetUInt(out var x) && b.TryGetUInt(out var y) && (ExpressionType)kind == ExpressionType.Equal ? x == y
                : Name(a, from, you) is { } one && Name(b, from, you) is { } other
                    ? (ExpressionType)kind switch
                    {
                        ExpressionType.Equal => one == other,
                        ExpressionType.NotEqual => one != other,
                        _ => null,
                    }
                : null;
        // The other numbers are for minions and the like, which none of these are.
        return
            test.TryGetParameterExpression(out var type, out var which)
            && (ExpressionType)type == ExpressionType.GlobalNumber
            && which.TryGetUInt(out var n)
            ? n == Woman && from.Woman
            : null;
    }
}
