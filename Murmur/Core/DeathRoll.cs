using System.Text.RegularExpressions;

namespace Murmur.Core;

public sealed partial class DeathRoll
{
    private readonly List<Game> games = [];

    [GeneratedRegex(@"\d+")]
    private static partial Regex Numbers();

    public static (int Roll, int Max)? Read(string text, string roller)
    {
        var from = roller.Length > 0 ? Math.Max(0, text.IndexOf(roller, StringComparison.Ordinal)) : 0;
        var n = Numbers().Matches(text[from..]);
        if (n.Count is 0 or > 2)
            return null;
        if (!int.TryParse(n[0].Value, out var a))
            return null;
        if (n.Count == 1)
            return (a, 999);
        if (!int.TryParse(n[1].Value, out var b))
            return null;
        // Some languages put the range first. The roll is never above its range.
        return a <= b ? (a, b) : (b, a);
    }

    // Several games can go on at once, and /random and /dice mix.
    public int[]? Add(int roll, int max, DateTime at)
    {
        games.RemoveAll(g => at - g.Last >= TimeSpan.FromMinutes(5));
        var game = games.FindLast(g => g.Steps[^1] == max);
        if (game is null)
        {
            game = new Game();
            // Somebody else may have rolled in between, so the roll before the last can be answered too.
            if (games.FindLast(g => g.Steps.Count > 1 && g.Steps[^2] == max) is { } before)
                game.Steps.AddRange(before.Steps[..^1]);
            games.Add(game);
        }

        game.Steps.Add(roll);
        game.Last = at;
        if (roll > 1)
            return null;
        games.Remove(game);
        return game.Steps.Count < 3 ? null : [.. game.Steps];
    }

    private sealed class Game
    {
        public readonly List<int> Steps = [];
        public DateTime Last;
    }
}
