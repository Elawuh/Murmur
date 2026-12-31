using System.Globalization;

namespace Murmur.Core;

// Writes down how long the parts of Murmur take, to look at afterwards or send along. Never with names or messages.
public sealed class CostLog(FrameCost cost, string file, Func<string> about, Func<string> setup)
{
    private const double Slow = 3;
    private const int Seconds = 10,
        MostSlow = 20;
    private const long Longest = 2_000_000;

    private static readonly Part[] Parts = Enum.GetValues<Part>();

    private readonly double[] sum = new double[Parts.Length];
    private readonly long[] bytes = new long[Parts.Length];
    private readonly List<string> lines = [];
    private readonly GameFrames game = new();
    private int seconds,
        slow,
        waits;
    private string started = "";
    private Task writing = Task.CompletedTask;

    // After each frame, and whether that was the last one of a second.
    public void Frame(bool second, double whole = 0, Doing doing = Doing.Nothing, Func<string>? around = null)
    {
        if (game.Add(whole, doing) && waits++ < MostSlow)
            lines.Add($"{Now} long {Number(whole)}: Murmur {Number(cost.LastTotal)} | {doing}{(around is null ? "" : ", " + around())}");
        if (cost.LastTotal > Slow && slow++ < MostSlow)
            lines.Add(
                Line("slow", cost.LastTotal, p => cost.Last(p), _ => "") + $" | cleaning {Number(cost.LastCleaning)} | {cost.LastNotes}"
            );
        if (!second)
            return;
        foreach (var p in Parts)
        {
            sum[(int)p] += cost.Average(p) / Seconds;
            bytes[(int)p] += cost.Bytes(p) / Seconds;
        }

        if (++seconds < Seconds)
            return;
        var total = Parts.Where(p => p != Part.Settings).Sum(p => sum[(int)p]);
        lines.Add(
            Line("average", total, p => sum[(int)p], p => $"/{Number(cost.Highest(p))}/{bytes[(int)p]}B")
                + (game.Take() is { Length: > 0 } g ? $" | {g}" : "")
                + $" | {about()}"
        );
        if (setup() is var now && now != started)
            lines.Insert(0, $"{Now} setup {started = now}");
        (seconds, slow, waits) = (0, 0, 0);
        Array.Clear(sum);
        Array.Clear(bytes);
        Write([.. lines]);
        lines.Clear();
    }

    // With the setup those lines were written with, which can be from long before.
    public static IEnumerable<string> NewerHalf(string[] all)
    {
        var from = all.Length / 2;
        var setup = all.Take(from + 1).LastOrDefault(l => l.Contains(" setup ", StringComparison.Ordinal));
        return setup is null || all[from] == setup ? all.Skip(from) : all.Skip(from).Prepend(setup);
    }

    private static string Line(string what, double total, Func<Part, double> of, Func<Part, string> more)
    {
        var parts = Parts.Where(p => of(p) >= 0.0005).OrderByDescending(of).Select(p => $"{p} {Number(of(p))}{more(p)}");
        return $"{Now} {what} {Number(total)}: {string.Join(", ", parts)}";
    }

    // The same everywhere: some countries count their years from another one.
    private static string Now => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Number(double ms) => ms.ToString("0.000", CultureInfo.InvariantCulture);

    private void Write(string[] all) =>
        writing = writing.ContinueWith(
            _ =>
            {
                try
                {
                    if (new FileInfo(file) is { Exists: true, Length: > Longest })
                        File.WriteAllLines(file, NewerHalf(File.ReadAllLines(file)));
                    File.AppendAllLines(file, all);
                }
                catch (IOException)
                {
                    // It is only for looking at, and the next lines come in ten seconds.
                }
            },
            TaskScheduler.Default
        );
}
