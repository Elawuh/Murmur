using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin;

namespace Murmur.Game;

// Most plugins keep no icon on the PC. Dalamud loads theirs for its installer and holds them until the game closes, so
// a copy is kept here once it has. When one is missing Dalamud is asked for it, as its installer does.
public sealed class BorrowedIcons(string folder) : IDisposable
{
    private const string Cache = "Dalamud.Interface.Internal.Windows.PluginImageCache";
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Guid Png = new("1b7cfaf4-713f-473c-bbcd-6137425faeaf");

    public Func<IDictionary?> Loaded = FromDalamud;
    public Action<string> Ask = AskDalamud;
    public Func<IDalamudTextureWrap, string, Task> Save = SaveCopy;

    private readonly ConcurrentDictionary<string, string> kept = Kept(folder);
    private readonly ConcurrentQueue<string> missing = [];
    private readonly HashSet<string> seen = [],
        asked = [];
    private Task copying = Task.CompletedTask;
    private volatile bool off;
    private bool mute;

    public string? Of(string plugin) => kept.GetValueOrDefault(plugin);

    // For one that is on the screen and has to do with a letter.
    public void Want(string plugin)
    {
        if (!off && !mute && !kept.ContainsKey(plugin) && asked.Add(plugin))
            missing.Enqueue(plugin);
    }

    public void Update()
    {
        if (off || !copying.IsCompleted)
            return;
        try
        {
            if (Loaded() is not { } loaded)
                return;
            while (missing.TryDequeue(out var plugin))
                AskFor(plugin);
            var found = new List<(string Plugin, IDalamudTextureWrap Icon)>();
            foreach (var p in Svc.Interface.InstalledPlugins)
            {
                if (seen.Contains(p.InternalName))
                    continue;
                // Still empty while an icon is on its way, or when there is none.
                var key = p.Manifest.WorkingPluginId.ToString();
                if (loaded[key] is null)
                    key = p.InternalName;
                if (loaded[key] is not { } entry)
                    continue;
                var icon =
                    entry.GetType().GetProperty("Texture")?.GetValue(entry) as IDalamudTextureWrap
                    ?? throw new MissingMemberException(entry.GetType().Name, "Texture");
                if (Closed(icon))
                {
                    // Its installer would fail on it too. Without it, Dalamud loads the icon again.
                    loaded.Remove(key);
                    continue;
                }

                seen.Add(p.InternalName);
                found.Add((p.InternalName, icon));
            }

            if (found.Count > 0)
                copying = Copy(found);
        }
        catch (Exception e)
        {
            off = true;
            Svc.Log.Warning(e, "Dalamud's plugin icons can't be read, so some plugins show a letter instead");
        }
    }

    private void AskFor(string plugin)
    {
        if (mute)
            return;
        try
        {
            Ask(plugin);
        }
        catch (Exception e)
        {
            mute = true;
            Svc.Log.Warning(e, "Dalamud can't be asked for plugin icons, only those it has loaded are used");
        }
    }

    private async Task Copy(List<(string Plugin, IDalamudTextureWrap Icon)> icons)
    {
        var copied = 0;
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var (plugin, icon) in icons)
            {
                if (off)
                    return;
                var file = Path.Combine(folder, plugin + ".png");
                await Save(icon, file).ConfigureAwait(false);
                kept[plugin] = file;
                copied++;
                if (Closed(icon))
                    throw new InvalidOperationException("Saving closed Dalamud's own icon.");
            }

            Svc.Log.Information("Plugin icons copied: {Copied}, kept: {Kept}", copied, kept.Count);
        }
        catch (Exception e)
        {
            off = true;
            Svc.Log.Warning(e, "Plugin icons can't be saved, {Copied} were", copied);
        }
    }

    // Not SaveToFileAsync: that closes the picture whatever it is told, and this one is Dalamud's.
    private static async Task SaveCopy(IDalamudTextureWrap icon, string file)
    {
        var part = file + ".part";
        await using (var stream = File.Create(part))
            await Svc.Readback.SaveToStreamAsync(icon, Png, stream, leaveWrapOpen: true, leaveStreamOpen: true).ConfigureAwait(false);
        File.Move(part, file, true);
    }

    private static bool Closed(IDalamudTextureWrap icon)
    {
        try
        {
            return icon.Handle.IsNull;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private static IDictionary? FromDalamud()
    {
        if (Service(Cache) is not { } cache)
            return null;
        return cache.GetType().GetField("pluginIconMap", Any)?.GetValue(cache) as IDictionary
            ?? throw new MissingFieldException(Cache, "pluginIconMap");
    }

    private static void AskDalamud(string plugin)
    {
        if (Service(Cache) is not { } cache || Service("Dalamud.Plugin.Internal.PluginManager") is not { } manager)
            return;
        var found = ((IEnumerable)Value(manager, "InstalledPlugins"))
            .Cast<object>()
            .Where(p => Value(p, "InternalName") as string == plugin)
            .MaxBy(p => (bool)Value(p, "IsLoaded"));
        if (found is null)
            return;
        var ask = cache.GetType().GetMethod("TryGetIcon", Any) ?? throw new MissingMethodException(Cache, "TryGetIcon");
        ask.Invoke(cache, [found, Value(found, "Manifest"), Value(found, "IsThirdParty"), null, null]);
    }

    private static object Value(object of, string name) =>
        of.GetType().GetProperty(name, Any)?.GetValue(of) ?? throw new MissingMemberException(of.GetType().Name, name);

    private static object? Service(string name)
    {
        var dalamud = typeof(IDalamudPlugin).Assembly;
        var get = dalamud.GetType("Dalamud.Service`1", true)!.MakeGenericType(dalamud.GetType(name, true)!).GetMethod("GetNullable")
            ?? throw new MissingMethodException("Dalamud.Service", "GetNullable");
        return get.Invoke(null, [Enum.Parse(get.GetParameters()[0].ParameterType, "None")]);
    }

    private static ConcurrentDictionary<string, string> Kept(string folder) =>
        new(
            Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*.png").Select(f => KeyValuePair.Create(Path.GetFileNameWithoutExtension(f), f))
                : []
        );

    public void Dispose() => off = true;
}
