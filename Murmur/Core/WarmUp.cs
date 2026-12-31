using System.Reflection;
using System.Runtime.CompilerServices;

namespace Murmur.Core;

// .NET only compiles code the first time it runs, which can be felt when a window opens. This does it beforehand, on the side.
public sealed class WarmUp : IDisposable
{
    private const BindingFlags Own =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    // The game waits no longer than this for it, however busy the PC is.
    public static TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly long began = System.Diagnostics.Stopwatch.GetTimestamp();
    private readonly CancellationTokenSource stop = new();
    private readonly Thread thread;

    public WarmUp(Action prepare)
    {
        thread = OnTheSide(() => Run(prepare));
    }

    public int Ready => ready;

    private int ready;

    // All that is on screen from the start.
    public bool ChatReady { get; private set; }

    public bool Done => !thread.IsAlive;

    // What runs before this is over compiles its own code, and the game stands still meanwhile.
    public bool Holds => !ChatReady && !Done && System.Diagnostics.Stopwatch.GetElapsedTime(began) < Patience;

    // Windows that aren't there from the start can wait until the chat is.
    private static readonly string[] Later =
    [
        "Settings",
        "Actions",
        "Log",
        "Web",
        "Compose",
        "Duel",
        "Note",
        "CatchUp",
        "StartWindow",
        "OldChat",
        "Picture",
        "Picker",
        "Spell",
        "ChatTwo",
        "WhatsNew",
        "Costs",
    ];

    private static bool CanWait(Type type)
    {
        while (type.DeclaringType is { } outer)
            type = outer;
        return Array.Exists(Later, l => type.Name.StartsWith(l, StringComparison.Ordinal));
    }

    private void Run(Action prepare)
    {
        try
        {
            var preparing = OnTheSide(() => Try(prepare));
            var types = typeof(WarmUp).Assembly.GetTypes().Where(t => !t.ContainsGenericParameters).ToLookup(CanWait);
            // Not on all there are: the game needs them too.
            var threads = Math.Clamp(Environment.ProcessorCount / 2, 1, 3);
            Compile([.. types[false].SelectMany(Of)], threads);
            Compile(Used(), threads);
            preparing.Join();
            ChatReady = true;
            Compile([.. types[true].SelectMany(Of)], 1);
        }
        catch (Exception)
        {
            // Something missing on this PC. Out of here it would close the game.
        }
    }

    private static IEnumerable<Action> Of(Type type) =>
        type.GetMethods(Own)
            .Cast<MethodBase>()
            .Concat(type.GetConstructors(Own))
            .Where(m => !m.IsAbstract && !m.ContainsGenericParameters && !(m.IsStatic && m.IsConstructor))
            .Select(m => new Action(() => RuntimeHelpers.PrepareMethod(m.MethodHandle)));

    // What we call of Dalamud's and .NET's, which is as much again. Our own file has a list of it.
    private static List<Action> Used()
    {
        const int Members = 0x0A000000,
            Generics = 0x2B000000;
        var module = typeof(WarmUp).Module;
        List<Action> all = [];
        foreach (var table in new[] { Members, Generics })
            for (var row = 1; ; row++)
            {
                try
                {
                    if (module.ResolveMember(table + row) is not MethodBase { IsAbstract: false, ContainsGenericParameters: false } m)
                        continue;
                    if (m.DeclaringType is not { ContainsGenericParameters: false } from)
                        continue;
                    RuntimeTypeHandle[] of =
                    [
                        .. from.GetGenericArguments().Concat(m.IsGenericMethod ? m.GetGenericArguments() : []).Select(t => t.TypeHandle),
                    ];
                    all.Add(() => RuntimeHelpers.PrepareMethod(m.MethodHandle, of.Length > 0 ? of : null));
                }
                catch (ArgumentOutOfRangeException)
                {
                    break; // the end of the list
                }
                catch (Exception)
                {
                    // Only known once it runs.
                }
            }
        return all;
    }

    // False when it is left for whoever needs it first.
    private static bool Try(Action act)
    {
        try
        {
            act();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Compile(IReadOnlyList<Action> all, int threads)
    {
        var next = -1;
        void Work()
        {
            while (!stop.IsCancellationRequested && Interlocked.Increment(ref next) is var i && i < all.Count)
                if (Try(all[i]))
                    Interlocked.Increment(ref ready);
        }

        var helpers = Enumerable.Range(1, threads - 1).Select(_ => OnTheSide(Work)).ToList();
        Work();
        helpers.ForEach(h => h.Join());
    }

    private static Thread OnTheSide(Action work)
    {
        var made = new Thread(() => work())
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
            Name = "Murmur warm-up",
        };
        made.Start();
        return made;
    }

    public void Dispose()
    {
        stop.Cancel();
        thread.Join(2000);
    }
}
