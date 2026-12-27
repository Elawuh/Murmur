using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Lumina.Excel.Sheets;
using Murmur.Store;

namespace Murmur.Game;

public sealed class EmoteBack : IDisposable
{
    private static readonly TimeSpan Together = TimeSpan.FromSeconds(3),
        Fresh = TimeSpan.FromMinutes(5);

    private readonly Plugin plugin;
    private Dictionary<uint, uint>? emotes;

    // The report and the chat line are two separate events, and either can be first. Every emote is kept until
    // its other half comes, also those for someone else, or a wave at a friend could be taken for one at you.
    private readonly List<(string Name, uint Emote, bool AtMe, DateTime When)> reports = [];
    private readonly List<(ChatMessage Message, DateTime When)> lines = [];
    private readonly Dictionary<(string, string), (bool Near, DateTime Until)> near = [];

    public Func<string, string, bool> IsNear = (name, world) => GameActions.Nearby(name, world) is not null;
    public Action<string, string> Target = (name, world) =>
    {
        if (GameActions.Nearby(name, world) is { } p)
            GameActions.Target(p);
    };

    public EmoteBack(Plugin plugin)
    {
        this.plugin = plugin;
        Svc.Chat.LogMessage += OnLog;
    }

    public void Dispose() => Svc.Chat.LogMessage -= OnLog;

    private void OnLog(ILogMessage e)
    {
        try
        {
            emotes ??= Svc
                .Data.GetExcelSheet<Emote>()
                .Where(x => x.LogMessageTargeted.RowId != 0 && x.TextCommand.RowId != 0)
                .GroupBy(x => x.LogMessageTargeted.RowId)
                .ToDictionary(g => g.Key, g => g.First().RowId);
            if (!emotes.TryGetValue(e.LogMessageId, out var emote) || e.SourceEntity is not { IsPlayer: true } from)
                return;
            var name = from.Name.ExtractText();
            if (name.Length == 0 || name == plugin.PlayerName)
                return;
            var atMe =
                e.TargetEntity is { IsPlayer: true } to
                && to.Name.ExtractText() == plugin.PlayerName
                && to.HomeWorldId == Svc.Player.HomeWorld.RowId;
            Forget();
            var at = lines.FindIndex(l => l.Message.Name == name);
            if (at < 0)
            {
                reports.Add((name, emote, atMe, DateTime.Now));
                return;
            }
            if (atMe)
                lines[at].Message.EmoteAtMe = emote;
            lines.RemoveAt(at);
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Could not read an emote");
        }
    }

    public void OnReceived(ChatMessage m)
    {
        if (m.Type != XivChatType.StandardEmote || m.Mine || m.Name.Length == 0)
            return;
        Forget();
        var at = reports.FindIndex(r => r.Name == m.Name);
        if (at < 0)
        {
            lines.Add((m, DateTime.Now));
            return;
        }
        if (reports[at].AtMe)
            m.EmoteAtMe = reports[at].Emote;
        reports.RemoveAt(at);
    }

    private void Forget()
    {
        var old = DateTime.Now - Together;
        reports.RemoveAll(r => r.When < old);
        lines.RemoveAll(l => l.When < old);
    }

    public EmoteInfo? For(ChatMessage m)
    {
        if (m.EmoteAtMe == 0 || !plugin.Config.EmoteBack || DateTime.Now - m.Time > Fresh)
            return null;
        if (!near.TryGetValue((m.Name, m.World), out var n) || DateTime.Now > n.Until)
        {
            if (near.Count > 50)
                near.Clear();
            near[(m.Name, m.World)] = n = (IsNear(m.Name, m.World), DateTime.Now.AddSeconds(0.5));
        }

        return n.Near && plugin.Actions.Emotes().FirstOrDefault(e => e.Id == m.EmoteAtMe) is { } e2 && GameActions.Unlocked(e2) ? e2 : null;
    }

    public void Do(ChatMessage m, EmoteInfo e)
    {
        Target(m.Name, m.World);
        if (plugin.Outbox.Send(e.Command, Core.Target.Say) is { } problem)
            plugin.Window.Input.Fail(problem);
        else
            m.EmoteAtMe = 0;
    }
}
