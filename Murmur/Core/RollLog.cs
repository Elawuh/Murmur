namespace Murmur.Core;

// The latest rolls by anyone, so a game that began before the window was opened can be picked up.
public sealed class RollLog
{
    private const int Most = 200;
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(5);
    private readonly List<(Roll Roll, DateTime At)> rolls = [];

    public void Add(Roll r, DateTime at)
    {
        if (rolls.Count == Most)
            rolls.RemoveAt(0);
        rolls.Add((r, at));
    }

    public void Clear() => rolls.Clear();

    // The unfinished game with this person. They must have rolled in it: my own first roll could be meant for anyone.
    // Rolls that answer somebody else, or that somebody else answered, are from another game.
    public List<Roll> With(string name, DateTime now)
    {
        List<Roll> game = [];
        Roll? mine = null;
        List<(int Value, DateTime At)> others = [];
        var last = DateTime.MinValue;
        foreach (var (r, at) in rolls)
        {
            if (!r.Mine && !r.By(name))
            {
                others.Add((r.Value, at));
                if (game.Count > 0 && !game[^1].Mine && game[^1].Value == r.Max)
                    game.Clear();
                continue;
            }

            if (at - last > Longest || (game.Count > 0 && game[^1].Value <= 1))
                game.Clear();
            if (at - last > Longest)
                mine = null;
            last = at;
            if (game.Count > 0 && r.Max == game[^1].Value && r.Mine != game[^1].Mine)
                game.Add(r);
            else if (r.Mine)
                mine = r;
            else if (mine is { } opening && r.Max == opening.Value)
                game = [opening, r];
            else if (others.Any(o => o.Value == r.Max && at - o.At <= Longest))
                game.Clear();
            else if (!game.Any(g => g.Value == r.Max))
                game = [r];
        }

        return now - last > Longest || (game.Count > 0 && game[^1].Value <= 1) ? [] : game;
    }
}
