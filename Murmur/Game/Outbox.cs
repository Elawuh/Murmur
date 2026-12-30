using System.Text;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using Murmur.Core;
using Murmur.Text;

namespace Murmur.Game;

public sealed unsafe partial class Outbox(AutoTranslate phrases)
{
    // What the game's own chat box allows: letters, numbers, symbols, game icons, payloads and CJK text.
    private const AllowedEntities Allowed = (AllowedEntities)0x27F | AllowedEntities.CJK;

    public Func<string, byte[]> Clean = CleanInGame;
    public Action<byte[]> Submit = SubmitInGame;

    public Func<bool> SpaceIsText = () => true;

    public event Action<string>? Sending;

    public DateTime LastSent { get; private set; }

    // Which line was sent last, and which one the game is being given at the moment.
    public int Last { get; private set; }
    public int Now { get; private set; }

    public int Budget(Target t) => Splitter.Limit - Encoding.UTF8.GetByteCount(t.Prefix);

    public List<string> Parts(string text, Target t, int alreadySent = 0) =>
        MeansCommand(text, alreadySent)
            ? Commands(text)
            : Splitter.Split(Emoji.ToShortcodes(text), Budget(t), phrases.Measure, alreadySent).ConvertAll(AsText);

    // One for each line that starts with a command, as in a macro.
    private static List<string> Commands(string text)
    {
        var parts = new List<string>();
        foreach (var line in text.Split(SoftWrap.Break).Select(l => l.Trim()).Where(l => l.Length > 0))
            if (parts.Count == 0 || IsCommand(line))
                parts.Add(line);
            else
                parts[^1] += " " + line;
        return parts;
    }

    // The game only knows a command with an ordinary space after it. Macros often have a wide one, or none before a 【.
    public static string Spaced(string line)
    {
        var end = 1;
        while (end < line.Length && char.IsAsciiLetterOrDigit(line[end]))
            end++;
        return end > 1 && end < line.Length && line[0] == '/' && line[end] > 127 ? $"{line[..end]} {line[end..]}" : line;
    }

    public static bool IsCommand(string line) => line.StartsWith('/');

    // What someone typed. Several lines are a macro, also with a space in front.
    // The rest of a long message only has one when it is text.
    public bool MeansCommand(string text, int alreadySent = 0) =>
        IsCommand(text) || (alreadySent == 0 && IsCommand(text.TrimStart()) && (!SpaceIsText() || text.Contains(SoftWrap.Break)));

    // Keeps a space in front of what would be a command otherwise.
    private static string AsText(string line) => IsCommand(line) ? " " + line : line;

    public byte[] Ready(string line, Target? t, out string? problem)
    {
        line = Spaced(Emoji.ToShortcodes(line));
        var typed = phrases.Encode(line.TrimStart(), Clean);
        byte[] bytes = IsCommand(line) ? typed : [.. Encoding.UTF8.GetBytes(t?.Prefix ?? ""), .. typed];
        problem =
            typed.Length == 0 ? "The game doesn't allow any of those characters in chat."
            : bytes.Length > Splitter.Limit ? $"Too long: {bytes.Length} of {Splitter.Limit}."
            : bytes.Contains((byte)0) ? "That message can't be sent."
            : null;
        return bytes;
    }

    public string? Send(string line, Target t)
    {
        line = Emoji.ToShortcodes(line).ReplaceLineEndings(" ").TrimEnd();
        if (line.Length == 0)
            return null;
        line = Addressed(line, t, out var problem);
        if (problem is not null)
            return problem;
        var bytes = Ready(line, t, out problem);
        if (problem is not null)
            return problem;

        LastSent = DateTime.UtcNow;
        Remember(IsCommand(line) ? CommandParser.Parse(line).Target : t);
        Sending?.Invoke(line);
        var number = ++Last;
        Svc.Framework.RunOnTick(() =>
        {
            try
            {
                Now = number;
                Submit(bytes);
            }
            catch (Exception e)
            {
                Svc.Log.Error(e, "Could not send a chat line");
            }
            finally
            {
                Now = 0;
            }
        });
        return null;
    }

    private static void SubmitInGame(byte[] bytes)
    {
        var ui = UIModule.Instance();
        if (ui == null || !Svc.ClientState.IsLoggedIn)
            return;
        var s = Utf8String.FromSequence(bytes);
        try
        {
            ui->ProcessChatBoxEntry(s);
        }
        finally
        {
            s->Dtor(true);
        }
    }

    private static byte[] CleanInGame(string text)
    {
        if (text.Length == 0)
            return [];
        var s = Utf8String.FromString(text);
        try
        {
            s->SanitizeString(Allowed);
            return s->AsSpan().ToArray();
        }
        finally
        {
            s->Dtor(true);
        }
    }
}
