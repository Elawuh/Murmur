using System.Runtime.CompilerServices;
using System.Runtime.Loader;

// Dalamud's libraries stay in their own folder.
var hooks = Environment.GetEnvironmentVariable("DALAMUD_HOME")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"XIVLauncher\addon\Hooks\dev");
AssemblyLoadContext.Default.Resolving += (c, n) =>
    File.Exists(Path.Combine(hooks, n.Name + ".dll")) ? c.LoadFromAssemblyPath(Path.Combine(hooks, n.Name + ".dll")) : null;
if (!Elsewhere.Go())
    Console.WriteLine("FAIL  the checks run in another time zone");
return Stage.Run(args.Length > 0 ? args[0] : ".", hooks, args.Length > 1 ? args[1] : "");

public static unsafe partial class Stage
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Run(string outDir, string hooks, string part) => new WindowTests(outDir, hooks).Run(part);
}
