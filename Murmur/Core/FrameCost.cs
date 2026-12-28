using System.Diagnostics;

namespace Murmur.Core;

// How long Murmur takes of each frame, as an average over the last second.
public sealed class FrameCost
{
    private long spent;
    private int frames;
    private long since = Stopwatch.GetTimestamp();

    public double Milliseconds { get; private set; }

    public static long Now => Stopwatch.GetTimestamp();

    public void Add(long ticks) => spent += ticks;

    public void Frame() => Frame(Now);

    public void Frame(long now)
    {
        frames++;
        if (now - since < Stopwatch.Frequency)
            return;
        Milliseconds = spent * 1000d / Stopwatch.Frequency / frames;
        (spent, frames, since) = (0, 0, now);
    }
}
