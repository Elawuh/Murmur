using System.Text;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using Murmur.Core;
using Murmur.Text;

namespace Murmur.Game;

public sealed unsafe class Outbox(AutoTranslate phrases)
{
    // What the game's own chat box allows: letters, numbers, symbols, game icons, payloads and CJK text.
    private const AllowedEntities Allowed = (AllowedEntities)0x27F | AllowedEntities.CJK;

    public Func<string, byte[]> Clean = CleanInGame;
    public Action<byte[]> Submit = SubmitInGame;

    public event Action<string>? Sending;

    public DateTime LastSent { get; private set; }

    public int Budget(Target t) => Splitter.Limit - Encoding.UTF8.GetByteCount(t.Prefix);

    public List<string> Parts(string text, Target t, int alreadySent = 0) =>
        IsCommand(text)
            ? [text.Replace(SoftWrap.Break.ToString(), "").Trim()]
            : Splitter.Split(Emoji.ToShortcodes(text), Budget(t), phrases.Measure, alreadySent);

    public static bool IsCommand(string text) => text.TrimStart().StartsWith('/');

    public byte[] Ready(string line, Target t, out string? problem)
    {
        line = Emoji.ToShortcodes(line);
        var typed = phrases.Encode(line, Clean);
        byte[] bytes = IsCommand(line) ? typed : [.. Encoding.UTF8.GetBytes(t.Prefix), .. typed];
        problem =
            typed.Length == 0 ? "The game doesn't allow any of those characters in chat."
            : bytes.Length > Splitter.Limit ? $"Too long: {bytes.Length} of {Splitter.Limit}."
            : bytes.Contains((byte)0) ? "That message can't be sent."
            : null;
        return bytes;
    }

    public string? Send(string line, Target t)
    {
        line = Emoji.ToShortcodes(line).ReplaceLineEndings(" ").Trim();
        if (line.Length == 0)
            return null;
        var bytes = Ready(line, t, out var problem);
        if (problem is not null)
            return problem;

        LastSent = DateTime.Now;
        Sending?.Invoke(line);
        Svc.Framework.RunOnTick(() =>
        {
            try
            {
                Submit(bytes);
            }
            catch (Exception e)
            {
                Svc.Log.Error(e, "Could not send a chat line");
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
