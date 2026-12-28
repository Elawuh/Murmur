using System.Text;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Lumina.Excel.Sheets;
using Murmur.Core;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.Game;

public sealed unsafe class EmoteBack : IDisposable
{
    private static readonly TimeSpan Together = TimeSpan.FromSeconds(3),
        Fresh = TimeSpan.FromMinutes(5),
        Report = TimeSpan.FromSeconds(1.5),
        Again = TimeSpan.FromSeconds(10);

    private readonly Plugin plugin;
    private Dictionary<uint, uint>? emotes;

    // The report and the chat line are two separate events, and either can be first. Every emote is kept until
    // its other half comes, also those for someone else, or a wave at a friend could be taken for one at you.
    private readonly List<(string Name, uint Emote, bool AtMe, DateTime When)> reports = [];
    private readonly List<(ChatMessage Message, DateTime When)> lines = [];
    private readonly Dictionary<(string, string), (bool Near, DateTime Until)> near = [];

    // Done to you, and not in chat yet. One that stays here was done without a message.
    private readonly List<(Doer Who, string World, uint Emote, DateTime When)> silent = [];
    private readonly Dictionary<string, DateTime> heard = [];
    private readonly Dictionary<(string, uint), DateTime> shown = [];
    private bool any;
    private readonly Hook<EmoteController.Delegates.PlayEmote>? hook;
    public Func<DateTime> Now = () => DateTime.UtcNow;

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
        var address = (nint)EmoteController.MemberFunctionPointers.PlayEmote;
        if (address == 0)
            return;
        hook = Svc.Hooks.HookFromAddress<EmoteController.Delegates.PlayEmote>(address, OnPlay);
        hook.Enable();
    }

    public void Dispose()
    {
        Svc.Chat.LogMessage -= OnLog;
        hook?.Dispose();
    }

    // The game does this for every emote of another player.
    private bool OnPlay(EmoteController* who, uint emote, EmoteController.PlayEmoteOption* how)
    {
        try
        {
            if (
                plugin.Config is { EmoteBack: true, SilentEmotes: true }
                && how != null
                && who != null
                && who->OwnerObject != null
                && who->OwnerObject->ObjectKind == ObjectKind.Pc
                && Svc.Objects.LocalPlayer is { } me
                && (ulong)how->TargetId == me.GameObjectId
                && who->OwnerObject->EntityId != me.EntityId
                && !Svc.ClientState.IsPvP
            )
                AtMe(
                    new Doer(who->OwnerObject->NameString, who->OwnerObject->Sex == 1),
                    Svc.Data.GetExcelSheet<World>().GetRowOrDefault(((Character*)who->OwnerObject)->HomeWorld)?.Name.ExtractText() ?? "",
                    emote
                );
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Could not read who did an emote");
        }

        return hook!.Original(who, emote, how);
    }

    public void AtMe(Doer who, string world, uint emote)
    {
        var name = who.Name;
        if (name.Length == 0 || (heard.TryGetValue(name, out var at) && Now() - at < Report))
            return;
        silent.RemoveAll(s => s.Who.Name == name);
        silent.Add((who, world, emote, Now()));
    }

    private void Heard(string name)
    {
        if (silent.RemoveAll(s => s.Who.Name == name) > 0)
            return;
        if (heard.Count > 50)
            heard.Clear();
        heard[name] = Now();
    }

    public void Update()
    {
        if (silent.Count == 0)
            return;
        foreach (var s in silent.Where(s => Now() - s.When >= Report).ToList())
        {
            silent.Remove(s);
            Tell(s.Who, s.World, s.Emote);
        }
    }

    private void Tell(Doer who, string world, uint emote)
    {
        var name = who.Name;
        // Some have several versions, like a hug for someone taller. The one with a command is the one to do.
        var log = Svc.Data.GetExcelSheet<Emote>().GetRowOrDefault(emote)?.LogMessageTargeted.RowId ?? 0;
        if (log == 0 || !ByMessage().TryGetValue(log, out var plain))
            return;
        if (plugin.Actions.Emotes().FirstOrDefault(e => e.Id == plain) is not { } known)
            return;
        // Some people don't stop at one.
        if (shown.TryGetValue((name, plain), out var last) && Now() - last < Again)
            return;
        if (shown.Count > 50)
            shown.Clear();
        shown[(name, plain)] = Now();
        var line = Svc.Data.GetExcelSheet<LogMessage>().GetRowOrDefault(log)?.Text;
        var text = (line is { } l ? EmoteText.AtYou(l, who, plugin.PlayerName) : null) ?? $"{name} does {known.Name} to you.";
        plugin.Listener.Put(
            new ChatMessage
            {
                Time = DateTime.Now,
                Type = XivChatType.StandardEmote,
                Conv = Convs.Near,
                Name = name,
                World = world,
                Body = Encoding.UTF8.GetBytes(text),
                Text = text,
                EmoteAtMe = plain,
            },
            false
        );
    }

    private Dictionary<uint, uint> ByMessage() =>
        emotes ??= Svc
            .Data.GetExcelSheet<Emote>()
            .Where(x => x.LogMessageTargeted.RowId != 0 && x.TextCommand.RowId != 0)
            .GroupBy(x => x.LogMessageTargeted.RowId)
            .ToDictionary(g => g.Key, g => g.First().RowId);

    private void OnLog(ILogMessage e)
    {
        try
        {
            if (!ByMessage().TryGetValue(e.LogMessageId, out var emote) || e.SourceEntity is not { IsPlayer: true } from)
                return;
            var name = from.Name.ExtractText();
            if (name.Length == 0 || name == plugin.PlayerName)
                return;
            Heard(name);
            var atMe =
                e.TargetEntity is { IsPlayer: true } to
                && to.Name.ExtractText() == plugin.PlayerName
                && to.HomeWorldId == Svc.Player.HomeWorld.RowId;
            Forget();
            var at = lines.FindIndex(l => l.Message.Name == name);
            if (at < 0)
            {
                reports.Add((name, emote, atMe, DateTime.UtcNow));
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
        if (m.Type != XivChatType.StandardEmote || m.Mine || m.Name.Length == 0 || m.EmoteAtMe > 0)
            return;
        Heard(m.Name);
        Forget();
        var at = reports.FindIndex(r => r.Name == m.Name);
        if (at < 0)
        {
            lines.Add((m, DateTime.UtcNow));
            return;
        }
        if (reports[at].AtMe)
            m.EmoteAtMe = reports[at].Emote;
        reports.RemoveAt(at);
    }

    private void Forget()
    {
        var old = DateTime.UtcNow - Together;
        reports.RemoveAll(r => r.When < old);
        lines.RemoveAll(l => l.When < old);
    }

    public EmoteInfo? For(ChatMessage m)
    {
        if (m.EmoteAtMe == 0 || !plugin.Config.EmoteBack || DateTime.Now - m.Time > Fresh)
            return null;
        if (!near.TryGetValue((m.Name, m.World), out var n) || DateTime.UtcNow > n.Until)
        {
            if (near.Count > 50)
                near.Clear();
            any = GameActions.AnyEmote;
            near[(m.Name, m.World)] = n = (IsNear(m.Name, m.World), DateTime.UtcNow.AddSeconds(0.5));
        }

        return n.Near && plugin.Actions.Emotes().FirstOrDefault(e => e.Id == m.EmoteAtMe) is { } e2 && (GameActions.Unlocked(e2) || any)
            ? e2
            : null;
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
