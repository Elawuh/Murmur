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
        thread = new Thread(() => Run(prepare))
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
            Name = "Murmur warm-up",
        };
        thread.Start();
    }

    public int Ready { get; private set; }

    public int Used { get; private set; }

    public bool Done => !thread.IsAlive;

    // What runs before this is over compiles its own code, and the game stands still meanwhile.
    public bool Holds => !Done && System.Diagnostics.Stopwatch.GetElapsedTime(began) < Patience;

    private void Run(Action prepare)
    {
        try
        {
            prepare();
        }
        catch (Exception)
        {
            // Whoever needs it first tries again.
        }

        try
        {
            CompileAll();
            CompileUsed();
        }
        catch (Exception)
        {
            // Something missing on this PC. Out of here it would close the game.
        }
    }

    private void CompileAll()
    {
        foreach (var type in typeof(WarmUp).Assembly.GetTypes().Where(t => !t.ContainsGenericParameters))
        foreach (var method in type.GetMethods(Own).Cast<MethodBase>().Concat(type.GetConstructors(Own)))
        {
            if (stop.IsCancellationRequested)
                return;
            if (method.IsAbstract || method.ContainsGenericParameters || method.IsStatic && method.IsConstructor)
                continue;
            try
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
                Ready++;
            }
            catch (Exception)
            {
                // It is compiled once it is needed then, as always.
            }
        }
    }

    // What we call of Dalamud's and .NET's, which is as much again. Our own file has a list of it.
    private void CompileUsed()
    {
        const int Members = 0x0A000000,
            Generics = 0x2B000000;
        var module = typeof(WarmUp).Module;
        foreach (var table in new[] { Members, Generics })
            for (var row = 1; !stop.IsCancellationRequested; row++)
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
                    RuntimeHelpers.PrepareMethod(m.MethodHandle, of.Length > 0 ? of : null);
                    Used++;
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
    }

    public void Dispose()
    {
        stop.Cancel();
        thread.Join(2000);
    }
}
