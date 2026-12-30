using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Text;

namespace Murmur.Store;

// What Chat 2 and XIV Messenger saved for a character before Murmur did. Their files are only read.
public sealed partial class OldChat(string plugins, History history, Action<Exception, string> fail) : IDisposable
{
    // Who is logged in, and what only the game knows.
    public sealed record Me(ulong Id, string Name, string World)
    {
        public required Func<uint, string> WorldName { get; init; }
        public required Func<byte[], byte[]> Resolve { get; init; }

        // Nothing from before this is wanted.
        public DateTime From { get; init; }
        public string Character => $"{Name}@{World}";
    }

    private CancellationTokenSource stop = new();
    private volatile string status = "";
    private volatile bool busy;

    public string Status => status;

    public bool Busy => busy;

    private string Database => Path.Combine(plugins, "ChatTwo", "chat-sqlite.db");

    private string Conversations => Path.Combine(plugins, "Messenger");

    public IEnumerable<string> Found()
    {
        if (File.Exists(Database))
            yield return "Chat 2";
        if (Directory.Exists(Conversations) && Directory.EnumerateFiles(Conversations, "*@*.txt").Any())
            yield return "XIV Messenger";
    }

    public void Start(Me me)
    {
        if (busy)
            return;
        (busy, status) = (true, "Looking…");
        var token = stop.Token;
        new Thread(() =>
        {
            try
            {
                var (count, whole) = Run(me, token);
                status =
                    (count == 0 ? "There was nothing older to import." : $"{count:N0} messages imported.")
                    + (whole ? "" : " Not everything could be read.");
            }
            catch (OperationCanceledException)
            {
                status = "";
            }
            catch (Exception e)
            {
                fail(e, "Could not import older chat");
                status = "That didn't work. The Dalamud log says why.";
            }
            finally
            {
                busy = false;
            }
        })
        {
            IsBackground = true,
            Name = "Murmur import",
            Priority = ThreadPriority.BelowNormal,
        }.Start();
    }

    public void Cancel()
    {
        stop.Cancel();
        stop = new CancellationTokenSource();
    }

    public void Dispose() => stop.Cancel();

    // Only from before the first message that is there already, so nothing comes in twice. Messenger only has tells, which
    // Chat 2 has as well, so that one fills in what is older still.
    public (int Count, bool Whole) Run(Me me, CancellationToken token)
    {
        var until = history.Since(me.Character);
        var whole = true;
        var count = 0;
        var tells = new List<ChatMessage>();
        Sqlite? db = null;
        try
        {
            var first = until;
            try
            {
                if (File.Exists(Database))
                    first = FirstIn(db = new Sqlite(Database), me, until);
            }
            catch (Exception e) when (e is IOException or DllNotFoundException)
            {
                fail(e, "Could not read the messages of Chat 2");
                (db, whole) = (null, false);
            }

            foreach (var file in Directory.Exists(Conversations) ? Directory.GetFiles(Conversations, "*@*.txt") : [])
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    tells.AddRange(Tells(file, me).Where(m => m.Time >= me.From && m.Time < first));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    fail(e, "Could not read a conversation of XIV Messenger");
                    whole = false;
                }
            }

            var all = tells.OrderBy(m => m.Time).Concat(db is null ? [] : Everything(db, me, until));
            var day = new List<ChatMessage>();
            foreach (var m in all)
            {
                token.ThrowIfCancellationRequested();
                if (day.Count > 0 && day[0].Time.Date != m.Time.Date)
                    Put();
                day.Add(m);
            }

            Put();

            void Put()
            {
                if (day.Count == 0)
                    return;
                status = $"Importing {day[0].Time.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}…";
                if (history.Import(me.Character, day))
                    count += day.Count;
                day.Clear();
            }
        }
        finally
        {
            db?.Dispose();
        }

        return (count, whole);
    }

    private static long Ms(DateTime t) => t.Year < 1971 ? 0 : new DateTimeOffset(t).ToUnixTimeMilliseconds();

    private static DateTime FirstIn(Sqlite db, Me me, DateTime until)
    {
        db.Ask("SELECT MIN(Date) FROM messages WHERE Receiver = ? AND Date >= ? AND Date < ?", (long)me.Id, Ms(me.From), Ms(until));
        return db.Next() && !db.IsNull(0) ? DateTimeOffset.FromUnixTimeMilliseconds(db.Number(0)).LocalDateTime : until;
    }

    private static IEnumerable<ChatMessage> Everything(Sqlite db, Me me, DateTime until)
    {
        db.Ask(
            """
            SELECT Date, ChatType, SenderSource, ContentSource, ExtraChatChannel FROM messages
            WHERE Receiver = ? AND Date >= ? AND Date < ? AND Deleted = 0 ORDER BY Date
            """,
            (long)me.Id,
            Ms(me.From),
            Ms(until)
        );
        while (db.Next())
            // ExtraChat has channels of its own, which Murmur doesn't.
            if (!db.Bytes(4).ContainsAnyExcept((byte)0, (byte)'0', (byte)'-') && Read(db, me) is { } m)
                yield return m;
    }

    private static ChatMessage? Read(Sqlite db, Me me)
    {
        var type = (XivChatType)db.Number(1);
        var tell = Convs.IsTellType(type);
        var conv = Convs.For(type);
        if (!Enum.IsDefined(type) || conv == Convs.Battle || (conv == Convs.Hidden && !tell))
            return null;
        var sender = Packed.Open(db.Bytes(2));
        var player = MessageText.Player(sender);
        var name = player?.Name ?? MessageText.CleanName(MessageText.Plain(sender));
        var world =
            player is { } p ? me.WorldName(p.World)
            : name.Length > 0 ? me.World
            : "";
        if (tell)
            conv = Convs.Tell(name, world);
        var mine = type == XivChatType.TellOutgoing || (!tell && name == me.Name && world == me.World);
        var body = me.Resolve(Packed.Open(db.Bytes(3)));
        return Make(
            DateTimeOffset.FromUnixTimeMilliseconds(db.Number(0)).LocalDateTime,
            type,
            conv,
            mine ? me.Name : name,
            mine ? me.World : world,
            mine,
            body
        );
    }

    private static ChatMessage? Make(DateTime time, XivChatType type, string conv, string name, string world, bool mine, byte[] body)
    {
        var text = MessageText.Plain(body);
        return text.Length == 0
            ? null
            : new ChatMessage
            {
                Time = time,
                Type = type,
                Conv = conv,
                Name = name,
                World = world,
                Mine = mine,
                Body = body,
                Text = text,
            };
    }

    // A file for each person, with what they and your characters wrote: "[2026.01.31 20:15:00 +00:00] From Name@World: text".
    // Which of your characters they wrote to isn't in there, so that goes by who answered.
    public static IEnumerable<ChatMessage> Tells(string file, Me me)
    {
        if (Path.GetFileNameWithoutExtension(file).Split('@') is not [var name, var world])
            yield break;
        var them = $"{name}@{world}";
        var lines = new List<(DateTime Time, string Who, string Text)>();
        foreach (var line in File.ReadLines(file, Encoding.UTF8))
            if (
                TellLine().Match(line) is { Success: true } m
                && DateTimeOffset.TryParseExact(
                    m.Groups[1].Value,
                    "yyyy.MM.dd HH:mm:ss zzz",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var time
                )
            )
                lines.Add((time.LocalDateTime, m.Groups[2].Value, m.Groups[3].Value));
        var conv = Convs.Tell(name, world);
        var to = lines.Find(l => l.Who != them).Who ?? me.Character;
        foreach (var (time, who, text) in lines)
        {
            if (who != them)
                to = who;
            if (to != me.Character)
                continue;
            var mine = who != them;
            var type = mine ? XivChatType.TellOutgoing : XivChatType.TellIncoming;
            if (Make(time, type, conv, mine ? me.Name : name, mine ? me.World : world, mine, Encoding.UTF8.GetBytes(text)) is { } m)
                yield return m;
        }
    }

    [GeneratedRegex(@"^\[([^\]]+)\] (?:\w+ )?([^ @:]+ [^ @:]+@[^ @:]+): (.*)$")]
    private static partial Regex TellLine();
}
