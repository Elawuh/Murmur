using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Lumina.Excel.Sheets;
using Lumina.Text;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.Game;

// The game reports a message it couldn't send in its log only. This puts the report into the conversation as well,
// and keeps the text so that it can be sent again.
public sealed class Unsent : IDisposable
{
    private static readonly TimeSpan Answered = TimeSpan.FromSeconds(3),
        Waiting = TimeSpan.FromSeconds(10);

    // Rows of the game's LogMessage sheet, so it works in every language.
    private static readonly HashSet<uint> TellFailed = [49, 50, 55, 690, 691, 1642, 3832, 3872, 3873, 3874, 7485, 7486, 9743],
        AnyFailed = [483, 484, 749, 1641, 1643, 3831, 3876, 3881, 7382, 7472];

    private readonly Plugin plugin;
    private readonly List<Message> sent = [];

    private sealed record Message(Target To, string Text, DateTime When)
    {
        public bool Arrived;
    }

    public Unsent(Plugin plugin)
    {
        this.plugin = plugin;
        Svc.Chat.LogMessage += OnLog;
    }

    public void Dispose() => Svc.Chat.LogMessage -= OnLog;

    public void Clear() => sent.Clear();

    public void Sent(Target to, string text)
    {
        Forget();
        if (to is { Chan: Chan.Tell, World.Length: 0 })
            to = to with { World = plugin.HomeWorld };
        sent.Add(new Message(to, text, DateTime.Now));
    }

    public void OnReceived(ChatMessage m)
    {
        if (m.Mine && !Convs.IsEmote(m.Type) && sent.Find(s => !s.Arrived && s.To.Conv == m.Conv) is { } there)
            there.Arrived = true;
    }

    private void Forget() => sent.RemoveAll(s => DateTime.Now - s.When > (s.Arrived ? Answered : Waiting));

    private void OnLog(ILogMessage e)
    {
        try
        {
            if (sent.Count == 0 || (!TellFailed.Contains(e.LogMessageId) && !AnyFailed.Contains(e.LogMessageId)))
                return;
            Forget();
            var could = sent.Where(s => s.To.Chan == Chan.Tell || AnyFailed.Contains(e.LogMessageId)).ToList();
            if ((could.Find(s => !s.Arrived) ?? could.LastOrDefault()) is not { } failed)
                return;
            sent.Remove(failed);
            var why = Text(e);
            var body = new SeStringBuilder().Append(why).ToArray();
            // Not from inside the game's own handling of the line.
            Svc.Framework.RunOnTick(() =>
                plugin.Listener.Put(
                    new ChatMessage
                    {
                        Time = DateTime.Now,
                        Type = XivChatType.ErrorMessage,
                        Conv = failed.To.Conv,
                        Body = body,
                        Text = why,
                        Quiet = true,
                        Unsent = (failed.To, failed.Text),
                    }
                )
            );
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Could not read why a message wasn't sent");
        }
    }

    private static string Text(ILogMessage e)
    {
        var s = e.FormatLogMessageForDebugging().ExtractText();
        if (s.Length == 0)
            s = Svc.Data.GetExcelSheet<LogMessage>().GetRowOrDefault(e.LogMessageId)?.Text.ExtractText() ?? "";
        s = s.ReplaceLineEndings(" ").Trim();
        return s.Length > 0 ? s : "That message wasn't sent.";
    }
}
