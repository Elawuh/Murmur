using System.Text.RegularExpressions;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Murmur.Core;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.Game;

public sealed partial class ChatListener : IDisposable
{
    private readonly Plugin plugin;
    private readonly DeathRoll deathRoll = new();
    private readonly LastHeard heard = new();
    private static string? diceWord;

    public event Action<ChatMessage>? Received;
    public event Action<ChatMessage>? CaughtUp;

    private static string DiceWord =>
        diceWord ??= Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Addon>().GetRowOrDefault(3567)?.Text.ExtractText().Trim() ?? "";

    public ChatListener(Plugin plugin)
    {
        this.plugin = plugin;
        // This is the last step of Dalamud's chat handling: other plugins have already added their
        // highlights and colours, and anything they chose to hide never gets here.
        Svc.Chat.ChatMessageUnhandled += OnMessage;
    }

    public void Dispose()
    {
        Svc.Chat.ChatMessageUnhandled -= OnMessage;
        heard.Leave(plugin.Character);
    }

    private void OnMessage(IChatMessage e)
    {
        using var _ = plugin.Cost.Of(Part.NewMessages);
        try
        {
            var line = new GameLog.Line(e.LogKind, e.Sender, e.Message, e.SourceKind, e.TargetKind, e.Timestamp);
            if (plugin.Character.Length == 0)
                heard.Unkept();
            if (!Gathers(line) && Read(line) is { } m)
                Put(m);
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Could not read a chat message of type {Type}", e.LogKind);
        }
    }

    private (GameLog.Line Line, string Start, List<string> Said, int Frames)? macro;

    // A translated macro is one message, not one for each of its lines.
    private bool Gathers(GameLog.Line line)
    {
        if (macro is null && (line.Type != XivChatType.Echo || !plugin.Config.Translations))
            return false;
        var text = line.Type == XivChatType.Echo ? line.Text.TextValue : "";
        if (macro is { } now && text.StartsWith("  ", StringComparison.Ordinal) && text.Trim().Length > 0)
        {
            now.Said.Add(text.Trim());
            return true;
        }

        PutMacro();
        if (Translation.Macro(text) is not { } start)
            return false;
        macro = (line, start, [], 0);
        return true;
    }

    private void PutMacro()
    {
        if (macro is not { } all)
            return;
        macro = null;
        var line = all.Line;
        if (all.Said.Count > 0)
        {
            var text = new Dalamud.Game.Text.SeStringHandling.SeStringBuilder().AddText(all.Start + all.Said[0]);
            foreach (var more in all.Said.Skip(1))
                text.Add(NewLinePayload.Payload).AddText(more);
            line = line with { Text = text.Build() };
        }

        if (Read(line) is { } m)
            Put(m);
    }

    // Its lines all come at once.
    public void Update()
    {
        if (macro is not { } now)
            return;
        if (now.Frames < 2)
            macro = now with { Frames = now.Frames + 1 };
        else
            PutMacro();
    }

    public void LoggedOut() => heard.Clear();

    // What was said while Murmur was being loaded, from the game's own log.
    public void CatchUp()
    {
        try
        {
            var missed = heard.Missed(plugin.Character);
            // The rest of the chat goes by the clock of this computer, and the two can differ by some seconds.
            var ahead = GameLog.Now() - (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var line in missed)
                if (Read(line.Time > 0 ? line with { Time = line.Time - ahead } : line) is { } m)
                {
                    plugin.Store.Add(m);
                    Save(m);
                    if (!plugin.IsMuted(m))
                        CaughtUp?.Invoke(m);
                }

            if (missed.Count > 0)
                Svc.Log.Info("Caught up on {Count} chat messages", missed.Count);
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Could not catch up on the chat");
        }
    }

    // Something Murmur itself has to say. Not saved.
    public void Note(string text) =>
        Put(
            new ChatMessage
            {
                Time = DateTime.Now,
                Type = XivChatType.Echo,
                Conv = Convs.Near,
                Body = System.Text.Encoding.UTF8.GetBytes(text),
                Text = text,
            },
            false
        );

    public void Put(ChatMessage m, bool keep = true)
    {
        plugin.Store.Add(m);
        if (m.Name.Length == 0 && Convs.IsEvents(m.Conv))
            plugin.PairStats.OnNotice(m.Text);
        if (m.Name.Length == 0)
            plugin.NameChanges.OnNotice(m.Text);
        if (keep)
            Save(m);
        if (!plugin.IsMuted(m))
            Received?.Invoke(m);
    }

    private void Save(ChatMessage m)
    {
        if (plugin.Config.SaveHistory && m.Conv != Convs.Battle)
            plugin.History.Add(plugin.Character, m);
    }

    private ChatMessage? Read(GameLog.Line e)
    {
        var type = e.Type;
        var isTell = Convs.IsTellType(type);
        var conv = Convs.For(type);
        if (!isTell && conv == Convs.Hidden)
            return null;
        // Before anything costly: a big fight sends many of these a second.
        if (conv == Convs.Battle && !Wanted(plugin.Config.Battle, e.Source, e.Target))
            return null;

        var player = e.Sender.Payloads.OfType<PlayerPayload>().FirstOrDefault();
        var name = player?.PlayerName ?? MessageText.CleanName(e.Sender.TextValue);
        var world =
            player is not null ? player.World.ValueNullable?.Name.ExtractText() ?? ""
            : name.Length > 0 ? plugin.HomeWorld
            : "";
        var outgoing = type == XivChatType.TellOutgoing;
        // In a sent tell, the "sender" is the person it went to.
        if (isTell)
            conv = Convs.Tell(name, world);
        // The game says who spoke. Comparing names alone would miss it when names are shown as initials.
        var mine =
            outgoing
            || (
                !isTell
                && name.Length > 0
                && (
                    e.Source == XivChatRelationKind.LocalPlayer
                    || (name == plugin.PlayerName && (player is null || world == plugin.HomeWorld))
                )
            );
        if (mine)
            (name, world) = (plugin.PlayerName, plugin.HomeWorld);

        var body = MessageText.Resolve(e.Text.Encode(), s => Svc.Evaluator.Evaluate(s));
        var text = MessageText.Plain(body);
        if (text.Length == 0)
            return null;
        // It goes where that was said, as the same kind of message.
        var quiet = false;
        ChatMessage? translates = null;
        if (
            type == XivChatType.Echo
            && plugin.Config.Translations
            && Translation.Read(text) is { } translation
            && plugin.Store.Translated(translation, text, DateTime.Now) is { } of
        )
            (translates, conv, type, name, world, mine, quiet) = (of, of.Conv, of.Type, "", "", false, true);
        var time = e.Time > 0 ? DateTimeOffset.FromUnixTimeSeconds(e.Time).LocalDateTime : DateTime.Now;

        int[]? rolls = null;
        if (type == XivChatType.RandomNumber && DeathRoll.Read(text, name) is { } random)
        {
            var me =
                mine
                || e.Source == XivChatRelationKind.LocalPlayer
                || You().IsMatch(text)
                || (plugin.PlayerName.Length > 0 && Duel.Mentions(text, plugin.PlayerName));
            rolls = deathRoll.Add(random.Roll, random.Max, time);
            quiet = plugin.Duel.OnRoll(new Roll(me, "", text, random.Roll, random.Max));
        }
        else if (!quiet && !Convs.IsEvents(conv) && MessageText.Dice(body, DiceWord) is { } dice && Duel.ReadDice(dice) is { } thrown)
        {
            rolls = deathRoll.Add(thrown.Roll, thrown.Max, time);
            quiet = plugin.Duel.OnRoll(new Roll(mine, name, dice, thrown.Roll, thrown.Max));
        }

        var talk = !Convs.IsEvents(conv) && name.Length > 0;
        return new ChatMessage
        {
            Time = time,
            Type = type,
            Conv = conv,
            Name = name,
            World = world,
            Mine = mine,
            Body = body,
            Text = text,
            Rolls = rolls,
            Quiet = quiet,
            Of = translates,
            Job = talk && (IsGroup(type) || !Svc.ClientState.IsPvP) ? plugin.Jobs.Names.Of(name, world) : (byte)0,
            Fighters = conv == Convs.Battle ? Fighters(text, e.Source) : null,
            Standing =
                conv == Convs.Novice && e.Sender.Payloads.OfType<IconPayload>().FirstOrDefault() is { } mark
                    ? (byte)Statuses.Standing(mark.Icon)
                    : (byte)0,
            Mention = !mine && talk && !Convs.IsEmote(type) && MessageText.Find(text, plugin.HighlightWords).At >= 0,
        };
    }

    public static bool IsGroup(XivChatType type) => type is XivChatType.Party or XivChatType.CrossParty or XivChatType.Alliance;

    private List<(string Text, byte Job)>? Fighters(string text, XivChatRelationKind source)
    {
        var found = plugin.Jobs.Names.In(text);
        if (
            source == XivChatRelationKind.LocalPlayer
            && text.StartsWith("You ", StringComparison.Ordinal)
            && plugin.Jobs.Names.Of(plugin.PlayerName, plugin.HomeWorld) is > 0 and var mine
        )
            (found ??= []).Add(("You", mine));
        return found;
    }

    [GeneratedRegex(@"^\S+\s+(You|Vous|Du)\b", RegexOptions.IgnoreCase)]
    private static partial Regex You();

    public static bool Wanted(BattleScope scope, XivChatRelationKind source, XivChatRelationKind target) =>
        scope switch
        {
            BattleScope.Mine => Mine(source) || Mine(target),
            BattleScope.Party => Mine(source) || Mine(target) || Party(source) || Party(target),
            BattleScope.Everyone => true,
            _ => false,
        };

    private static bool Mine(XivChatRelationKind k) => k is XivChatRelationKind.LocalPlayer or XivChatRelationKind.PetOrCompanion;

    private static bool Party(XivChatRelationKind k) => k is XivChatRelationKind.PartyMember or XivChatRelationKind.PetOrCompanionParty;
}
