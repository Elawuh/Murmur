using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Murmur.Web;

// Who may use the page. Browsers get a long random key for the passcode, and only a hash of that key is kept.
public sealed class Gate(Func<DateTime> now)
{
    public const int Tries = 5,
        TriesOfAll = 30;

    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private static readonly TimeSpan Memory = TimeSpan.FromMinutes(10),
        Unused = TimeSpan.FromDays(30);

    private readonly Lock gate = new();
    private readonly List<(IPAddress From, DateTime At)> misses = [];
    private Dictionary<string, DateTime> keys = [];
    private byte[] code = [];

    // Goes up when what should be saved is different.
    public int Changes { get; private set; }

    public static string NewCode() => RandomNumberGenerator.GetString(Letters, 4) + "-" + RandomNumberGenerator.GetString(Letters, 4);

    public void Use(string passcode, IReadOnlyDictionary<string, DateTime> known)
    {
        lock (gate)
        {
            code = passcode.Length > 0 ? Hash(Bare(passcode)) : [];
            keys = known.Where(k => now() - k.Value < Unused).ToDictionary();
        }
    }

    public Dictionary<string, DateTime> Known()
    {
        lock (gate)
            return new Dictionary<string, DateTime>(keys);
    }

    public int Count
    {
        get
        {
            lock (gate)
                return keys.Count;
        }
    }

    // A key when the passcode is right, or how long to wait after too many wrong ones.
    public (string? Key, TimeSpan Wait) Enter(IPAddress from, string given)
    {
        lock (gate)
        {
            misses.RemoveAll(m => now() - m.At > Memory);
            var here = misses.FindAll(m => m.From.Equals(from));
            var most =
                here.Count >= Tries ? here
                : misses.Count >= TriesOfAll ? misses
                : null;
            if (most is not null)
                return (null, most[0].At + Memory - now());
            if (code.Length == 0 || !CryptographicOperations.FixedTimeEquals(Hash(Bare(given)), code))
            {
                misses.Add((from, now()));
                return (null, default);
            }

            misses.RemoveAll(m => m.From.Equals(from));
            var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            keys[Name(key)] = now();
            Changes++;
            return (key, default);
        }
    }

    public bool Knows(string key)
    {
        if (key.Length != 64)
            return false;
        lock (gate)
        {
            var name = Name(key);
            if (!keys.TryGetValue(name, out var last))
                return false;
            if (now() - last >= Unused)
            {
                keys.Remove(name);
                Changes++;
                return false;
            }

            if (now() - last > TimeSpan.FromHours(12))
            {
                keys[name] = now();
                Changes++;
            }

            return true;
        }
    }

    public void Leave(string key)
    {
        lock (gate)
            if (keys.Remove(Name(key)))
                Changes++;
    }

    public void LeaveAll()
    {
        lock (gate)
        {
            keys.Clear();
            Changes++;
        }
    }

    public static string Name(string key) => Convert.ToHexStringLower(Hash(key));

    private static string Bare(string s) => string.Concat(s.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static byte[] Hash(string s) => SHA256.HashData(Encoding.UTF8.GetBytes(s));
}
