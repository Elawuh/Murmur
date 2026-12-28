using System.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Murmur.Core;

namespace Murmur.Game;

// The game's own list of macros: 100 for the character and 100 for all of them.
public sealed unsafe class GameMacros(Plugin plugin)
{
    public const int LongestName = 20;
    private const uint FirstIcon = 66001;

    public Func<bool, List<MacroInfo>> All = plugin.Actions.Macros;
    public Func<bool, int, List<byte[]>> Read = ReadInGame;
    public Action<bool, int, byte[], List<byte[]>> Write = WriteInGame;

    // While its window is open the game has its own copy, which would be saved over this one.
    public Func<bool> Open = () => Svc.GameGui.GetAddonByName<AtkUnitBase>("Macro") is var a && a != null && a->IsVisible;

    public string? Save(CustomCommand c, bool shared, int at)
    {
        if (c.TooMuch(null) is { } problem)
            return problem;
        if (Open())
            return "Close the game's macro window first.";
        var lines = new List<byte[]>();
        foreach (var line in c.Lines())
        {
            // A line of text goes where the game's chat is.
            var bytes = plugin.Outbox.Ready(line, null, out var wrong);
            if (wrong is not null)
                return wrong;
            lines.Add(bytes);
        }

        var name = plugin.Outbox.Clean(c.Name);
        Write(shared, at, name, lines);
        (c.Slot, c.Shared, c.Owner) = (at, shared, shared ? "" : plugin.Character);
        c.Kept = Content(Encoding.UTF8.GetString(name), lines);
        return null;
    }

    // Another character has other macros in those places.
    public bool HasPlace(CustomCommand c) => c.Slot >= 0 && (c.Shared || (c.Owner.Length > 0 && c.Owner == plugin.Character));

    // Whether that place still has what was last seen there.
    public bool Unchanged(CustomCommand c) =>
        All(c.Shared).Find(m => m.Index == c.Slot) is { } now && Content(Name(now), Read(now.Shared, now.Index)) == c.Kept;

    private string Content(string name, List<byte[]> lines) => $"{name}\n{string.Join('\n', lines.Select(Text))}".TrimEnd('\n');

    // One without a name is listed by its number.
    private static string Name(MacroInfo m) => m.Name == $"Macro {m.Index}" ? "" : m.Name;

    public CustomCommand Load(MacroInfo m)
    {
        var there = Read(m.Shared, m.Index);
        var lines = there.ConvertAll(Text);
        while (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        return new CustomCommand
        {
            Macro = true,
            Name = Name(m),
            Text = string.Join('\n', lines),
            Slot = m.Index,
            Shared = m.Shared,
            Owner = m.Shared ? "" : plugin.Character,
            Kept = Content(Name(m), there),
        };
    }

    private string Text(byte[] line)
    {
        var text = new StringBuilder();
        foreach (var p in SeString.Parse(line).Payloads)
            if (p is AutoTranslatePayload a && plugin.Phrases.All.FirstOrDefault(o => o.GroupId == a.Group && o.Key == a.Key) is { } phrase)
                text.Append(phrase.Token);
            else if (p is ITextProvider t)
                text.Append(t.Text);
        return text.ToString();
    }

    private static List<byte[]> ReadInGame(bool shared, int at)
    {
        var lines = new List<byte[]>();
        var all = RaptureMacroModule.Instance();
        var macro = all == null ? null : all->GetMacro(shared ? 1u : 0u, (uint)at);
        if (macro != null)
            foreach (ref var line in macro->Lines)
                lines.Add(line.AsSpan().ToArray());
        return lines;
    }

    private static void WriteInGame(bool shared, int at, byte[] name, List<byte[]> lines) =>
        Svc.Framework.RunOnTick(() =>
        {
            var all = RaptureMacroModule.Instance();
            var set = shared ? 1u : 0u;
            var macro = all == null || !Svc.ClientState.IsLoggedIn ? null : all->GetMacro(set, (uint)at);
            if (macro == null)
                return;
            macro->Name.SetString([.. name, 0]);
            for (var i = 0; i < macro->Lines.Length; i++)
                macro->Lines[i].SetString(i < lines.Count ? [.. lines[i], 0] : [0]);
            if (macro->IconId == 0)
                macro->SetIcon(FirstIcon);
            all->SetSavePendingFlag(true, set);
        });
}
