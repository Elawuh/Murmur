using System.Net.Http;
using System.Reflection;
using Newtonsoft.Json.Linq;

namespace Murmur.Game;

// Looks in the plugin list Murmur was installed from, so it only speaks up once the installer has the update too.
public sealed class UpdateCheck(string from, Version own) : IDisposable
{
    private const string Home = "https://raw.githubusercontent.com/elawuh/Murmur/main/repo.json";
    private static readonly TimeSpan Every = TimeSpan.FromHours(3);

    // Tests replace this, so they never go online.
    public static Func<string, CancellationToken, Task<string>> Fetch = Download;

    private readonly CancellationTokenSource stop = new();
    private readonly string list = Uri.TryCreate(from, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? from : Home;
    private Task<string>? asking;
    private DateTime next = DateTime.Now.AddMinutes(1);

    public Version? Newer { get; private set; }

    public static Version Own => Assembly.GetExecutingAssembly().GetName().Version!;

    public void Update(DateTime now)
    {
        if (asking is { IsCompleted: true } done)
        {
            asking = null;
            // Being offline is nothing to bother anyone with. It just asks again later.
            if (done.IsCompletedSuccessfully)
                Newer = Find(done.Result, own);
            else
                Svc.Log.Debug(done.Exception?.GetBaseException(), "The plugin list could not be read");
        }

        if (asking is not null || now < next)
            return;
        next = now + Every;
        asking = Task.Run(() => Fetch(list, stop.Token));
    }

    public static Version? Find(string list, Version own)
    {
        try
        {
            foreach (var entry in JArray.Parse(list).OfType<JObject>())
                if (
                    (string?)entry["InternalName"] == "Murmur"
                    && Version.TryParse((string?)entry["AssemblyVersion"], out var version)
                    && version > own
                    // One for a newer Dalamud can't be installed yet.
                    && ((int?)entry["DalamudApiLevel"] ?? Level) == Level
                )
                    return version;
        }
        catch (Exception e) when (e is Newtonsoft.Json.JsonException or FormatException or ArgumentException or OverflowException)
        {
            Svc.Log.Debug(e, "The plugin list makes no sense");
        }

        return null;
    }

    private static int Level { get; } = typeof(Dalamud.Plugin.IDalamudPlugin).Assembly.GetName().Version!.Major;

    private static async Task<string> Download(string list, CancellationToken stop)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 8 << 20 };
        return await client.GetStringAsync(list, stop).ConfigureAwait(false);
    }

    public void Dispose()
    {
        stop.Cancel();
        stop.Dispose();
    }
}
