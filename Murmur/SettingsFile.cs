using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Murmur;

// Two games can run at once with the same settings file. Each one only writes what was changed in it, so that the
// last one to save doesn't undo what the other did. What the other changed shows after the next start.
public sealed class SettingsFile(Func<Configuration?> read, Action<Configuration> write, Func<DateTime?> written, Action<Exception> broken)
{
    private static readonly JsonSerializerSettings Json = new() { ObjectCreationHandling = ObjectCreationHandling.Replace };

    private string last = "";
    private DateTime? stamp;

    // From the first time on that something else wrote the file, there may be things in it that this game doesn't know.
    private bool shared;

    public Configuration Load()
    {
        stamp = written();
        var c = Read() ?? new Configuration { Welcome = true };
        // Up to 0.5.0 each start added one more.
        c.OnlineOpen = c.OnlineOpen.Distinct().ToList();
        last = JsonConvert.SerializeObject(c, Json);
        return c;
    }

    // A game that crashed while saving can leave half a file behind. Starting over is better than not starting.
    private Configuration? Read()
    {
        try
        {
            return read();
        }
        catch (Exception e) when (e is JsonException || e.InnerException is JsonException)
        {
            broken(e);
            return null;
        }
    }

    private Task writing = Task.CompletedTask;

    public void Save(Configuration c)
    {
        SaveLater(c, null);
        writing.GetAwaiter().GetResult();
    }

    // Disks and virus scanners can take their time, and the game doesn't wait for them this way.
    public void SaveLater(Configuration c, Action<Exception>? failed)
    {
        var mine = JsonConvert.SerializeObject(c, Json);
        writing = writing.ContinueWith(
            _ =>
            {
                try
                {
                    Write(mine);
                }
                catch (Exception e) when (failed is not null)
                {
                    failed(e);
                }
            },
            TaskScheduler.Default
        );
    }

    public bool Finish(TimeSpan most) => writing.Wait(most);

    private void Write(string mine)
    {
        shared |= written() != stamp;
        var both = shared && Read() is { } other ? Join(mine, JsonConvert.SerializeObject(other, Json)) : null;
        write(both ?? JsonConvert.DeserializeObject<Configuration>(mine, Json)!);
        (last, stamp) = (mine, written());
    }

    private Configuration? Join(string mine, string theirs) =>
        JsonConvert.DeserializeObject<Configuration>(
            Merge(JObject.Parse(last), JObject.Parse(mine), JObject.Parse(theirs)).ToString(),
            Json
        );

    public static JObject Merge(JObject before, JObject mine, JObject theirs)
    {
        var all = new JObject();
        foreach (var key in theirs.Properties().Concat(mine.Properties()).Select(p => p.Name).Distinct())
        {
            var (b, m, t) = (before[key], mine[key], theirs[key]);
            var use =
                JToken.DeepEquals(b, m) ? t
                : m is JObject mo && t is JObject to ? Merge(b as JObject ?? [], mo, to)
                : m;
            if (use is not null)
                all[key] = use.DeepClone();
        }

        return all;
    }
}
