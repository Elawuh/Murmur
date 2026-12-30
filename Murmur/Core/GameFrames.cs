using System.Globalization;

namespace Murmur.Core;

public enum Doing
{
    Nothing,
    Pointing,
    Focus,
}

// How long whole frames of the game take, and whether that has to do with someone's name being pointed at. What the game
// and other plugins do then is not in Murmur's own time.
public sealed class GameFrames
{
    private const double Long = 33;
    private static readonly string[] Names = ["frame", "pointing", "focus"];

    private readonly double[] sum = new double[Names.Length],
        most = new double[Names.Length];
    private readonly int[] frames = new int[Names.Length];
    private double usual;

    // Whether it was a long one, next to those before it.
    public bool Add(double ms, Doing doing)
    {
        if (ms <= 0)
            return false;
        var i = (int)doing;
        sum[i] += ms;
        most[i] = Math.Max(most[i], ms);
        frames[i]++;
        var stands = usual > 0 && ms > Long && ms > usual * 2;
        usual = usual == 0 ? ms : usual + ((ms - usual) * 0.05);
        return stands;
    }

    // Middle, longest and how many of each kind since the last time.
    public string Take()
    {
        var all = Enumerable
            .Range(0, Names.Length)
            .Where(i => frames[i] > 0)
            .Select(i => string.Create(CultureInfo.InvariantCulture, $"{Names[i]} {sum[i] / frames[i]:0.0}/{most[i]:0.0} x{frames[i]}"));
        var text = string.Join(", ", all);
        Array.Clear(sum);
        Array.Clear(most);
        Array.Clear(frames);
        return text;
    }
}
