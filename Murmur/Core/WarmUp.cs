using System.Reflection;
using System.Runtime.CompilerServices;

namespace Murmur.Core;

// .NET only compiles code the first time it runs, which can be felt when a window opens. This does it beforehand, on the side.
public sealed class WarmUp : IDisposable
{
    private const BindingFlags Own =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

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

    public bool Done => !thread.IsAlive;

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

    public void Dispose()
    {
        stop.Cancel();
        thread.Join(2000);
    }
}
