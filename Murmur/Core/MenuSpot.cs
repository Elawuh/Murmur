using System.Numerics;

namespace Murmur.Core;

// The game draws its windows below every plugin's, so its menu has to go where none of Murmur's are.
public static class MenuSpot
{
    private const float Gap = 6;

    public static Vector2 Find(
        Vector2 size,
        Vector2 pointer,
        IReadOnlyList<(Vector2 At, Vector2 Size)> taken,
        (Vector2 At, Vector2 Size) screen
    )
    {
        var (from, to) = (screen.At, Vector2.Max(screen.At, screen.At + screen.Size - size));
        return taken
            .SelectMany(w =>
                new[]
                {
                    new Vector2(w.At.X + w.Size.X + Gap, pointer.Y),
                    new Vector2(w.At.X - size.X - Gap, pointer.Y),
                    new Vector2(pointer.X, w.At.Y - size.Y - Gap),
                    new Vector2(pointer.X, w.At.Y + w.Size.Y + Gap),
                }.Select((at, kind) => (At: Vector2.Clamp(at, from, to), Kind: kind))
            )
            .Append((At: Vector2.Clamp(pointer, from, to), Kind: 4))
            // To the right when there's room, like the game's own menus, unless that is a long way off.
            .MinBy(s =>
                (
                    taken.Sum(w => Covered(s.At, size, w)),
                    (s.Kind * size.X) + Vector2.Distance(pointer, Vector2.Clamp(pointer, s.At, s.At + size))
                )
            )
            .At;
    }

    public static float Covered(Vector2 at, Vector2 size, (Vector2 At, Vector2 Size) window)
    {
        var both = Vector2.Min(at + size, window.At + window.Size) - Vector2.Max(at, window.At);
        return Math.Max(0, both.X) * Math.Max(0, both.Y);
    }
}
