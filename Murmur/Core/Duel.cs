using System.Text.RegularExpressions;

namespace Murmur.Core;

public readonly record struct Roll(bool Mine, string Name, string Text, int Value, int Max)
{
    public bool By(string name) => !Mine && (Name.Length > 0 ? Name == name : Duel.Mentions(Text, name));
}

public sealed partial class Duel(string name, string world, int start)
{
    public const int Lowest = 2,
        Highest = 999;

    public int Start = Math.Clamp(start, Lowest, Highest);

    public string Name => name;

    public string Called = name.Split(' ')[0];

    public string World => world;

    public List<(bool Mine, int Value)> Rolls { get; } = [];

    public int Won { get; private set; }

    public int Lost { get; private set; }

    public string Note { get; private set; } = "";

    public bool Over => Rolls.Count > 0 && Rolls[^1].Value <= 1;

    public bool MyTurn => Rolls.Count == 0 || Over || !Rolls[^1].Mine;

    public int Next => Rolls.Count == 0 || Over ? Start : Rolls[^1].Value;

    public void NewGame()
    {
        Rolls.Clear();
        Note = "";
    }

    public void Resume(IEnumerable<Roll> game)
    {
        NewGame();
        Rolls.AddRange(game.Select(r => (r.Mine, r.Value)));
    }

    public bool Add(Roll r)
    {
        if (!r.Mine && !r.By(name))
            return false;
        var opening = Rolls.Count == 0 || Over;
        if (!opening && (r.Max != Next || r.Mine == Rolls[^1].Mine))
        {
            var who = r.Mine ? "You" : Called;
            Note = r.Mine == Rolls[^1].Mine ? $"{who} rolled {r.Value} out of turn" : $"{who} rolled out of {r.Max}, not {Next}";
            return true;
        }

        if (opening)
            Rolls.Clear();
        Note = "";
        Rolls.Add((r.Mine, r.Value));
        if (Over)
        {
            if (r.Mine)
                Lost++;
            else
                Won++;
        }
        return true;
    }

    public static bool Mentions(string text, string name)
    {
        var p = name.Split(' ');
        if (p.Length != 2 || p[0].Length == 0 || p[1].Length == 0)
            return name.Length > 0 && text.Contains(name, StringComparison.Ordinal);
        return new[] { name, $"{p[0]} {p[1][0]}.", $"{p[0][0]}. {p[1]}", $"{p[0][0]}. {p[1][0]}." }.Any(n =>
            text.Contains(n, StringComparison.Ordinal)
        );
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex Numbers();

    public static (int Roll, int Max)? ReadDice(string text)
    {
        var n = Numbers().Matches(text).Select(m => int.TryParse(m.Value, out var v) ? v : -1).ToList();
        return n switch
        {
            [var roll] when roll is >= 0 and <= Highest => (roll, Highest),
            [1, var max, var roll] when max is >= Lowest and <= Highest && roll >= 1 && roll <= max => (roll, max),
            _ => null,
        };
    }
}
