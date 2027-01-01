using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace Murmur.Core;

// Actions and buttons as a piece of text to send to someone. It comes from anyone, so everything read from it is cut
// down to what could have been made here.
public sealed partial class Shared
{
    private const string Mark = "MURMUR1:";

    private const int MostRead = 512 * 1024,
        MostThings = 200,
        Deepest = 6;

    public List<BarButton> Buttons = [];
    public List<CustomCommand> Actions = [];

    // Which plugin a command is from, for those who don't have it.
    public Dictionary<string, string> From = [];

    [JsonIgnore]
    public bool Empty => Buttons.Count == 0 && Actions.Count == 0;

    [JsonIgnore]
    public IEnumerable<string> Lines =>
        BarButtons.All(Buttons).Select(b => b.Line).Concat(Actions.SelectMany(a => a.Lines())).Where(l => l.Length > 0);

    private static readonly JsonSerializerSettings Json = new()
    {
        DefaultValueHandling = DefaultValueHandling.Ignore,
        TypeNameHandling = TypeNameHandling.None,
        MaxDepth = 32,
    };

    public string Write()
    {
        var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(Clean(), Json));
        using var to = new MemoryStream();
        using (var zip = new DeflateStream(to, CompressionLevel.SmallestSize))
            zip.Write(bytes);
        return Mark + Convert.ToBase64String(to.ToArray());
    }

    // Null when there is none in it.
    public static Shared? Read(string text)
    {
        if (text.Length > MostRead || Sent().Match(text) is not { Success: true } sent)
            return null;
        try
        {
            using var from = new MemoryStream(Convert.FromBase64String(Gaps().Replace(sent.Groups["all"].Value, "")));
            using var zip = new DeflateStream(from, CompressionMode.Decompress);
            // A small piece can unpack to a huge one.
            var room = new byte[MostRead + 1];
            var read = zip.ReadAtLeast(room, room.Length, false);
            if (read > MostRead)
                return null;
            var all = JsonConvert.DeserializeObject<Shared>(Encoding.UTF8.GetString(room, 0, read), Json)?.Clean();
            return all is null or { Empty: true } ? null : all;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or JsonException)
        {
            return null;
        }
    }

    private Shared Clean()
    {
        var left = MostThings;
        return new Shared
        {
            Buttons = Clean(Buttons, 0, ref left),
            Actions =
            [
                .. (Actions ?? [])
                    .Where(a => a is not null)
                    .Take(MostThings)
                    .Select(a => new CustomCommand
                    {
                        Name = a.Macro ? Cut(a.Name, 20) : CustomCommand.Clean(Cut(a.Name, 24)),
                        Text = string.Join('\n', (a.Text ?? "").ReplaceLineEndings("\n").Split('\n').Take(60).Select(l => Cut(l, 400))),
                        Macro = a.Macro,
                        Label = Cut(a.Label, 30),
                        About = Cut(a.About, 80),
                        OnNames = a.OnNames,
                    })
                    .Where(a => a.Name.Length > 0 || a.Text.Length > 0),
            ],
            From = (From ?? [])
                .Take(MostThings)
                .Where(f => f.Key.StartsWith('/') && f.Value is { Length: > 0 })
                .Select(f => (Command: Cut(f.Key, 40), Plugin: Cut(f.Value, 40)))
                .DistinctBy(f => f.Command, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(f => f.Command, f => f.Plugin, StringComparer.OrdinalIgnoreCase),
        };
    }

    // Murmur's own buttons stay behind: everyone has those, each only once.
    private static List<BarButton> Clean(List<BarButton>? all, int deep, ref int left)
    {
        var clean = new List<BarButton>();
        if (deep > Deepest)
            return clean;
        foreach (var b in all ?? [])
        {
            if (b is null || b.Tool is { Length: > 0 } || left-- <= 0)
                continue;
            clean.Add(
                new BarButton
                {
                    Name = Cut(b.Name, 24),
                    Line = Cut(b.Line, 400),
                    Folder = b.Folder,
                    Items = Clean(b.Items, deep + 1, ref left),
                    Arguments = b.Arguments,
                    Without = Cut(b.Without),
                    Words = Cut(b.Words),
                    Icon = b.Icon,
                    Colour = b.Colour,
                    Letters = Cut(b.Letters, 8),
                    // A file is only on one computer, and its path can have someone's name in it.
                    Face = b.Face is ['/', not '/', ..] ? Cut(b.Face, 40) : "",
                }
            );
        }

        return clean;
    }

    private static List<string> Cut(List<string>? all) =>
        [.. (all ?? []).Take(MostThings).Select(w => Cut(w, 120)).Where(w => w.Trim().Length > 0)];

    private static string Cut(string? s, int most)
    {
        s = string.Concat((s ?? "").Where(c => !char.IsControl(c)));
        return s.Length <= most ? s
            : char.IsHighSurrogate(s[most - 1]) ? s[..(most - 1)]
            : s[..most];
    }

    [GeneratedRegex(Mark + @"(?<all>[A-Za-z0-9+/=\s]+)")]
    private static partial Regex Sent();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Gaps();

    // In with the others. Gives back what is new; an action there already isn't added twice.
    public void AddTo(List<CustomCommand> actions, List<BarButton> bar)
    {
        foreach (var a in Actions)
        {
            if (actions.Exists(o => o.Macro == a.Macro && o.Name == a.Name && o.Text == a.Text))
                continue;
            if (!a.Macro && Used(a.Name))
            {
                var n = 2;
                while (Used(a.Name + n) || Actions.Exists(o => o.Name == a.Name + n))
                    n++;
                BarButtons.Renamed(Buttons, a.Name, a.Name + n);
                a.Name += n;
            }

            actions.Add(a);
        }

        foreach (var b in Buttons)
            Add(b, null);

        bool Used(string name) => actions.Exists(o => !o.Macro && o.Name == name);

        void Add(BarButton b, BarButton? folder)
        {
            var items = b.Items;
            b.Items = [];
            BarButtons.Add(bar, b, folder);
            foreach (var i in items)
                Add(i, b);
        }
    }
}
