namespace Murmur.Core;

// With many pairs or a slower computer a look takes longer, so there is more time between them. One slow look, like the
// very first, changes nothing.
public sealed class Pace
{
    private const double Fine = 5;
    private static readonly TimeSpan Most = TimeSpan.FromSeconds(7);
    private readonly double[] last = new double[3];
    private int at;

    // How much longer to wait than usual.
    public TimeSpan Rest(TimeSpan took)
    {
        last[at++ % last.Length] = took.TotalMilliseconds;
        var over = last.Min() - Fine;
        return over <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Min(over / 2, Most.TotalSeconds));
    }
}
