using System.Diagnostics;

namespace Murmur.Core;

public enum Part
{
    Messages,
    TextBox,
    Tabs,
    ChatWindow,
    Popouts,
    SideTabs,
    Pills,
    ServerBar,
    OtherWindows,
    NewMessages,
    Pairs,
    Watchers,
    Moodles,
    People,
    Checks,
    Keys,
    Browser,
    GameChat,
    Layout,
    Saving,
    Rest,

    // Left out of the total: it is only there while someone looks at the numbers.
    Settings,
}

// The slowest frame of a short while, what took the most of it, and how long the game took for all of that frame.
public readonly record struct Moment(double Milliseconds, Part Most, double Whole = 0);

public readonly record struct Worst(double Milliseconds, Part Most, DateTime At);

// How long Murmur takes of each frame, as an average over the last second. Time in one part inside another only
// counts for the inner one, so that together they are the total. Only for the game's own thread.
public sealed class FrameCost(Func<long>? clock = null)
{
    private const int Outside = -1;
    private const int Remembered = 10;

    public const int Moments = 200;
    private const int Lasts = 10;

    // In milliseconds. Slower than this can be noticed.
    public const double SlowFrame = 3;

    // Starting up is slow, and would be the slowest of every session.
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(10);

    private static readonly int Parts = Enum.GetValues<Part>().Length;

    private readonly Func<long> clock = clock ?? Stopwatch.GetTimestamp;
    private readonly long[] frame = new long[Parts];
    private readonly long[] last = new long[Parts];
    private readonly long[] sum = new long[Parts];
    private readonly double[] average = new double[Parts];
    private readonly long[] made = new long[Parts];
    private readonly long[] bytes = new long[Parts];
    private readonly long[,] highest = new long[Remembered, Parts];
    private readonly long[] session = new long[Parts];
    private readonly Moment[] moments = new Moment[Moments];
    private readonly long[,] shares = new long[Moments, Parts];
    private readonly (double Whole, double Murmur)[] longest = new (double, double)[Moments];

    private int current = Outside;
    private long from;
    private long had;
    private TimeSpan cleaned;
    private TimeSpan cleaning;
    private int frames;
    private int second;
    private long? since;
    private long? began;
    private double wholes;
    private long moment;
    private Part lastMost;
    private readonly List<string> notes = [];
    private int asked;

    // Otherwise it only measures while someone looks at the numbers.
    public bool Always { get; set; } = true;

    public bool On { get; private set; } = true;

    public void Ask() => asked = Lasts;

    public double Milliseconds { get; private set; }

    // The frame that just ended.
    public double LastTotal { get; private set; }

    public double Last(Part p) => InMilliseconds(last[(int)p]);

    // Of that, how long everything stood still for .NET to clean up memory, which any plugin can be the reason for.
    public double LastCleaning { get; private set; }

    // What happened in it that doesn't happen in most.
    public string LastNotes { get; private set; } = "";

    public void Note(string what)
    {
        if (On)
            notes.Add(what);
    }

    // Names a step in the notes when it was slow.
    public Step Slow(string what) => new(this, On ? clock() : null, what);

    public readonly struct Step(FrameCost cost, long? from, string what) : IDisposable
    {
        private const double Worth = 2;

        public void Dispose()
        {
            if (from is not { } start)
                return;
            var took = InMilliseconds(cost.clock() - start);
            if (took >= Worth)
                cost.Note(FormattableString.Invariant($"{what} {took:0.0}"));
        }
    }

    // Memory asked for in each frame, which has to be cleaned up later.
    public long Bytes(Part p) => bytes[(int)p];

    public double Average(Part p) => average[(int)p];

    // In one frame, over the last ten seconds.
    public double Highest(Part p)
    {
        var most = 0L;
        for (var i = 0; i < Remembered; i++)
            most = Math.Max(most, highest[i, (int)p]);
        return InMilliseconds(most);
    }

    // In one frame, since it was last started over.
    public double Session(Part p) => InMilliseconds(session[(int)p]);

    public Worst Slowest { get; private set; }

    public int SlowFrames { get; private set; }

    // How long the game takes for a whole frame, as an average over the last second.
    public double Whole { get; private set; }

    // The longest frame of the game in the last ten seconds, and how much of it was Murmur.
    public (double Whole, double Murmur) Longest => longest.Max();

    public void StartOver()
    {
        Array.Clear(session);
        (Slowest, SlowFrames) = (default, 0);
    }

    // The last ten seconds, oldest first.
    public Moment At(int i) => moments[(moment + 1 + i) % Moments];

    public double At(int i, Part p) => InMilliseconds(shares[(moment + 1 + i) % Moments, (int)p]);

    public Timing Of(Part p)
    {
        if (!On)
            return default;
        var before = current;
        Switch(before == (int)Part.Settings ? before : (int)p);
        return new Timing(this, before);
    }

    // Whether a second is over, and the averages are new.
    public bool Frame(double whole = 0)
    {
        var on = Always || asked > 0;
        asked = Math.Max(0, asked - 1);
        if (on != On)
        {
            On = on;
            Reset();
            return false;
        }

        if (!On)
            return false;
        var now = clock();
        since ??= now;
        began ??= now;
        frames++;
        wholes += whole;
        Remember(now, whole);
        if (now - began >= Settling.TotalSeconds * Stopwatch.Frequency)
            Keep();
        (LastCleaning, cleaning) = (cleaning.TotalMilliseconds, TimeSpan.Zero);
        LastNotes = notes.Count > 0 ? string.Join("; ", notes) : "";
        notes.Clear();
        for (var i = 0; i < Parts; i++)
        {
            sum[i] += frame[i];
            highest[second, i] = Math.Max(highest[second, i], frame[i]);
            (last[i], frame[i]) = (frame[i], 0);
        }

        if (now - since < Stopwatch.Frequency)
            return false;
        Milliseconds = 0;
        second = (second + 1) % Remembered;
        for (var i = 0; i < Parts; i++)
        {
            average[i] = InMilliseconds(sum[i]) / frames;
            (bytes[i], made[i]) = (made[i] / frames, 0);
            if (i != (int)Part.Settings)
                Milliseconds += average[i];
            (sum[i], highest[second, i]) = (0, 0);
        }

        Whole = wholes / frames;
        (frames, wholes, since) = (0, 0, now);
        return true;
    }

    private void Reset()
    {
        foreach (var all in new Array[] { frame, last, sum, average, made, bytes, highest, moments, shares, longest })
            Array.Clear(all);
        notes.Clear();
        (Milliseconds, LastTotal, LastCleaning, LastNotes) = (0, 0, 0, "");
        (cleaning, frames, since, began, wholes, Whole) = (TimeSpan.Zero, 0, null, null, 0, 0);
        StartOver();
    }

    private void Keep()
    {
        for (var i = 0; i < Parts; i++)
            session[i] = Math.Max(session[i], frame[i]);
        if (LastTotal > SlowFrame)
            SlowFrames++;
        if (LastTotal > Slowest.Milliseconds)
            Slowest = new Worst(LastTotal, lastMost, DateTime.Now);
    }

    private void Remember(long now, double whole)
    {
        var at = now / (Stopwatch.Frequency * Remembered / Moments);
        // Nothing was measured while the game stood still.
        for (var i = Math.Max(moment + 1, at - Moments + 1); i <= at; i++)
            Clear((int)(i % Moments));
        moment = at;
        var (total, most) = (0L, 0);
        for (var i = 0; i < (int)Part.Settings; i++)
        {
            total += frame[i];
            if (frame[i] > frame[most])
                most = i;
        }

        (LastTotal, lastMost) = (InMilliseconds(total), (Part)most);
        var slot = (int)(at % Moments);
        if (whole > longest[slot].Whole)
            longest[slot] = (whole, LastTotal);
        if (LastTotal <= moments[slot].Milliseconds)
            return;
        moments[slot] = new Moment(LastTotal, lastMost, whole);
        for (var i = 0; i < Parts; i++)
            shares[slot, i] = frame[i];
    }

    private void Clear(int i)
    {
        (moments[i], longest[i]) = (default, default);
        for (var p = 0; p < Parts; p++)
            shares[i, p] = 0;
    }

    private static double InMilliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency;

    private void Switch(int to)
    {
        var (now, has) = (clock(), GC.GetAllocatedBytesForCurrentThread());
        if (current != Outside)
        {
            frame[current] += now - from;
            made[current] += has - had;
        }

        // Only on the way in and out, as this takes longer.
        if (current == Outside)
            cleaned = GC.GetTotalPauseDuration();
        else if (to == Outside)
            cleaning += GC.GetTotalPauseDuration() - cleaned;
        (current, from, had) = (to, now, has);
    }

    public readonly struct Timing(FrameCost? cost, int before) : IDisposable
    {
        public void Dispose() => cost?.Switch(before);
    }
}
