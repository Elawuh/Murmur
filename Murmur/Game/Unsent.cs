using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Lumina.Excel.Sheets;
using Lumina.Text;
using Murmur.Core;
using Murmur.Store;
using Murmur.UI;

namespace Murmur.Game;

// The game reports a message it couldn't send in its log only. This puts the report into the conversation as well,
// and keeps the text so that it can be sent again. One that only came too soon waits here, with those entered after it, and
// they go out in order a moment apart: still one message for each Enter.
public sealed class Unsent : IDisposable
{
    private static readonly TimeSpan Answered = TimeSpan.FromSeconds(3),
        Waiting = TimeSpan.FromSeconds(10);

    // Rows of the game's LogMessage sheet, so it works in every language.
    private static readonly HashSet<uint> TellFailed = [49, 50, 55, 690, 691, 1642, 3832, 3872, 3873, 3874, 7485, 7486, 9743],
        AnyFailed = [483, 484, 749, 1641, 1643, 3810, 3831, 3876, 3881, 7382, 7472],
        // Nothing wrong with those, only too soon after the last one.
        TooFast = [749, 3810];

    private readonly Plugin plugin;
    private readonly List<Message> sent = [];
    private readonly List<Message> waiting = [];
    private const int MostTries = 5,
        MostWaiting = 20;
    public float Least = 1;
    private DateTime due;
    private int entered;
    private string lastTo = "",
        lastWhy = "";

    // Via is what the text box was set to, which a command can differ from.
    private sealed class Message(Target to, string line, Target via, string text, bool part, ChatInput from, int order)
    {
        public readonly Target To = to,
            Via = via;
        public readonly string Line = line,
            Text = text;
        public readonly bool Part = part;
        public readonly ChatInput From = from;
        public readonly int Order = order;
        public DateTime When = DateTime.UtcNow;
        public int Number,
            Tries;
        public bool Arrived;
    }

    public Unsent(Plugin plugin)
    {
        this.plugin = plugin;
        Svc.Chat.LogMessage += OnLog;
    }

    public void Dispose() => Svc.Chat.LogMessage -= OnLog;

    public void Clear()
    {
        sent.Clear();
        waiting.Clear();
        due = default;
    }

    // Part is one of a long message, whose rest is still in the text box.
    public void Sent(Target to, string line, Target via, string text, bool part, ChatInput from)
    {
        if (to.Chan == Chan.Echo)
            return;
        Forget();
        var m = New(to, line, via, text, part, from);
        m.Number = plugin.Outbox.Last;
        sent.Add(m);
    }

    private Message New(Target to, string line, Target via, string text, bool part, ChatInput from) =>
        new(to is { Chan: Chan.Tell, World.Length: 0 } ? to with { World = plugin.HomeWorld } : to, line, via, text, part, from, ++entered);

    // Whether something entered now has to wait behind others.
    public bool Holds(Target to) =>
        (waiting.Count > 0 || DateTime.UtcNow < due)
        && (IsLimited(to.Chan) || to.Prefix == lastTo || waiting.Exists(m => m.To.Prefix == to.Prefix));

    // These share one limit.
    private static bool IsLimited(Chan c) => c is Chan.Say or Chan.Yell or Chan.Shout or Chan.Tell;

    public string? Hold(Target to, string line, Target via, ChatInput from)
    {
        if (waiting.Count >= MostWaiting)
            return "Too many messages are waiting";
        plugin.Outbox.Ready(line, via, out var problem);
        if (problem is null)
            waiting.Add(New(to, line, via, line, false, from));
        return problem;
    }

    public int WaitingIn(ChatInput box)
    {
        var n = 0;
        foreach (var m in waiting)
            if (m.From == box)
                n++;
        return n;
    }

    public List<string> TakeBack(ChatInput box)
    {
        var mine = waiting.Where(m => m.From == box).Select(m => m.Text).ToList();
        waiting.RemoveAll(m => m.From == box);
        return mine;
    }

    public void Update()
    {
        if (waiting.Count == 0 || DateTime.UtcNow < due || !ChatWindow.GameReady)
            return;
        if (!plugin.Config.TakeBack)
        {
            GiveUp();
            return;
        }

        Forget();
        var m = waiting[0];
        waiting.RemoveAt(0);
        if (plugin.Outbox.Send(m.Line, m.Via) is { } problem)
        {
            Report(m, problem, false);
            return;
        }

        (m.When, m.Number, m.Arrived) = (DateTime.UtcNow, plugin.Outbox.Last, false);
        sent.Add(m);
        WaitAfter(m);
    }

    // Longer each time it was refused.
    private void WaitAfter(Message m)
    {
        lastTo = m.To.Prefix;
        due = DateTime.UtcNow + TimeSpan.FromSeconds(Math.Max(Least, plugin.Config.HeldPause) * (m.Tries + 1));
    }

    private void GiveUp()
    {
        var all = waiting.ToList();
        waiting.Clear();
        due = default;
        foreach (var m in all)
            Report(m, lastWhy, false);
    }

    public void OnReceived(ChatMessage m)
    {
        if (!m.Mine || Convs.IsEmote(m.Type) || sent.Count == 0)
            return;
        var there = sent.Find(s => !s.Arrived && s.To.Conv == m.Conv && s.Text == m.Text)
            ?? sent.Find(s => !s.Arrived && s.To.Conv == m.Conv);
        if (there is not null)
            there.Arrived = true;
    }

    private void Forget() => sent.RemoveAll(s => DateTime.UtcNow - s.When > (s.Arrived ? Answered : Waiting));

    private void OnLog(ILogMessage e)
    {
        try
        {
            if (sent.Count == 0 || (!TellFailed.Contains(e.LogMessageId) && !AnyFailed.Contains(e.LogMessageId)))
                return;
            Forget();
            var could = sent.Where(s => s.To.Chan == Chan.Tell || AnyFailed.Contains(e.LogMessageId)).ToList();
            var fast = TooFast.Contains(e.LogMessageId);
            // It may answer while it is given the line.
            var failed = could.Find(s => s.Number == plugin.Outbox.Now)
                ?? could.Find(s => !s.Arrived)
                ?? (fast ? null : could.LastOrDefault());
            if (failed is null)
                return;
            sent.Remove(failed);
            var why = Text(e);
            if (!fast || failed.Part || !plugin.Config.TakeBack)
            {
                Report(failed, why, fast);
                return;
            }

            // Back to where it was, in front of what came after it.
            failed.Tries++;
            lastWhy = why;
            var at = waiting.FindIndex(m => m.Order > failed.Order);
            waiting.Insert(at < 0 ? waiting.Count : at, failed);
            WaitAfter(failed);
            if (failed.Tries >= MostTries)
                GiveUp();
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Could not read why a message wasn't sent");
        }
    }

    private void Report(Message failed, string why, bool toBox) =>
        // Not from inside the game's own handling of the line.
        Svc.Framework.RunOnTick(() =>
        {
            var back = toBox && failed.From.TakeBack(failed.To, failed.Text);
            plugin.Listener.Put(
                new ChatMessage
                {
                    Time = DateTime.Now,
                    Type = XivChatType.ErrorMessage,
                    Conv = failed.To.Conv,
                    Body = new SeStringBuilder().Append(why).ToArray(),
                    Text = why,
                    Quiet = true,
                    Unsent = back ? null : (failed.To, failed.Text),
                }
            );
        });

    private static string Text(ILogMessage e)
    {
        var s = e.FormatLogMessageForDebugging().ExtractText();
        if (s.Length == 0)
            s = Svc.Data.GetExcelSheet<LogMessage>().GetRowOrDefault(e.LogMessageId)?.Text.ExtractText() ?? "";
        s = s.ReplaceLineEndings(" ").Trim();
        return s.Length > 0 ? s : "That message wasn't sent.";
    }
}
