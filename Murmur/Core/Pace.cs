namespace Murmur.Core;

// With many pairs or a slower computer a look takes longer, so there is more time between them. One slow look, like the
// very first, changes nothing.
public sealed class Pace
{
    private const double Fine = 5;
    private readonly double[] last = new double[3];
    private int at;

    // How many times the usual wait is added at most.
    public double Most = 3;

    public TimeSpan Rest(TimeSpan took, TimeSpan usual)
    {
        last[at++ % last.Length] = took.TotalMilliseconds;
        return usual * Math.Clamp((last.Min() - Fine) / Fine, 0, Most);
    }
}
