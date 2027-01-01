using System.Buffers;
using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dalamud.Game.Text;
using Murmur.Text;

namespace Murmur.Store;

// Reads one saved line after another into the same buffers, so that looking through years of them leaves no garbage.
public sealed class SavedLine
{
    // The year 9999. Anything after can't be a time.
    private const long LastTime = 253_370_764_800;

    private readonly HashSet<string> strings = [];
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> known;
    private byte[] body = new byte[2048];
    private char[] chars = new char[2048];
    private int bodyLength;
    private long time;
    private int[]? rolls;
    private byte job,
        standing;
    private string? plain;

    public SavedLine() => known = strings.GetAlternateLookup<ReadOnlySpan<char>>();

    public string Conv { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string World { get; private set; } = "";
    public XivChatType Type { get; private set; }
    public bool Mine { get; private set; }
    public bool Mention { get; private set; }
    public DateTime Time => DateTimeOffset.FromUnixTimeSeconds(time).LocalDateTime;

    public static string Write(ChatMessage m) =>
        JsonSerializer.Serialize(
            new Line(
                new DateTimeOffset(m.Time).ToUnixTimeSeconds(),
                (int)m.Type,
                m.Conv,
                m.Name,
                m.World,
                m.Mine,
                Convert.ToBase64String(m.Body),
                m.Rolls,
                m.Mention,
                m.Job,
                m.Standing
            )
        );

    // False for a damaged one.
    public bool Read(ReadOnlySpan<byte> line)
    {
        (time, Type, Conv, Name, World, Mine, Mention) = (0, 0, "", "", "", false, false);
        (bodyLength, rolls, job, plain) = (-1, null, 0, null);
        standing = 0;
        try
        {
            var r = new Utf8JsonReader(line);
            if (!r.Read() || r.TokenType != JsonTokenType.StartObject)
                return false;
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                var what = r.ValueSpan.Length == 1 ? r.ValueSpan[0] : (byte)0;
                r.Read();
                switch (what)
                {
                    case (byte)'T':
                        time = r.GetInt64();
                        break;
                    case (byte)'K':
                        Type = (XivChatType)r.GetInt32();
                        break;
                    case (byte)'C':
                        Conv = String(ref r);
                        break;
                    case (byte)'N':
                        Name = String(ref r);
                        break;
                    case (byte)'W':
                        World = String(ref r);
                        break;
                    case (byte)'M':
                        Mine = r.GetBoolean();
                        break;
                    case (byte)'H':
                        Mention = r.GetBoolean();
                        break;
                    case (byte)'J':
                        job = r.GetByte();
                        break;
                    case (byte)'S':
                        standing = r.GetByte();
                        break;
                    case (byte)'R':
                        rolls = JsonSerializer.Deserialize<int[]>(ref r);
                        break;
                    case (byte)'B':
                        if (body.Length < r.ValueSpan.Length)
                            body = new byte[r.ValueSpan.Length * 2];
                        var n = r.CopyString(body);
                        if (Base64.DecodeFromUtf8InPlace(body.AsSpan(0, n), out bodyLength) != OperationStatus.Done)
                            return false;
                        // Imported before these were known to be packed.
                        bodyLength = Packed.Open(body.AsSpan(0, bodyLength));
                        break;
                    default:
                        r.Skip();
                        break;
                }
            }

            return bodyLength >= 0 && r.TokenType == JsonTokenType.EndObject && time is >= 0 and < LastTime;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    private string String(ref Utf8JsonReader r)
    {
        if (r.TokenType == JsonTokenType.Null)
            return "";
        if (chars.Length < r.ValueSpan.Length)
            chars = new char[r.ValueSpan.Length * 2];
        var s = chars.AsSpan(0, r.CopyString(chars));
        if (known.TryGetValue(s, out var had))
            return had;
        var made = s.ToString();
        strings.Add(made);
        return made;
    }

    // Valid until the next line is read.
    public ReadOnlySpan<char> Text
    {
        get
        {
            var b = body.AsSpan(0, bodyLength);
            // Links, colours and icons begin with this. Without any it is only text.
            if (b.Contains((byte)2))
                return plain ??= MessageText.Plain(b);
            if (chars.Length < bodyLength)
                chars = new char[bodyLength * 2];
            return chars.AsSpan(0, Encoding.UTF8.GetChars(b, chars));
        }
    }

    public ChatMessage Message()
    {
        var b = body.AsSpan(0, bodyLength).ToArray();
        return new ChatMessage
        {
            Time = Time,
            Type = Type,
            Conv = Conv,
            Name = Name,
            World = World,
            Mine = Mine,
            Body = b,
            Text = MessageText.Plain(b),
            Rolls = rolls,
            Mention = Mention,
            Job = job,
            Standing = standing,
            Old = true,
        };
    }

    private sealed record Line(
        long T,
        int K,
        string C,
        string N,
        string W,
        bool M,
        string B,
        int[]? R,
        bool H,
        byte J = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] byte S = 0
    );
}
