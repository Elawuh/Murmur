using System.Runtime.InteropServices;
using Dalamud.Game.Command;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using Murmur.Core;
using Murmur.Text;

namespace Murmur.Game;

// One line is sent as if typed. More are run by the game's own macro player, so its limits and waits apply.
// The player's saved macros are not touched.
public sealed unsafe class CustomCommands(Plugin plugin) : IDisposable
{
    public Func<bool> Locked = () => RaptureShellModule.Instance() is var s && s != null && s->MacroLocked;
    public Func<bool> InMacro = () => RaptureShellModule.Instance() is var s && s != null && s->MacroCurrentLine >= 0;
    public Action<List<byte[]>>? Play;
    public Func<string, string, bool> Near = (name, world) => GameActions.Nearby(name, world) is not null;
    public Func<string, string, bool> Aim = (name, world) =>
    {
        if (GameActions.Nearby(name, world) is not { } p)
            return false;
        GameActions.Target(p);
        return true;
    };

    private readonly HashSet<string> registered = [];
    private RaptureMacroModule.Macro* macro;
    private (string Name, bool Taken) looked = ("", false);

    private static string Detail(CustomCommand c) =>
        c.About.Trim() is { Length: > 0 } about ? about
        : c.Label.Trim() is { Length: > 0 } label ? label
        : c.IsShortcut ? c.Lines()[0]
        : "Your action";

    public IEnumerable<CustomCommand> Actions => plugin.Config.Commands.Where(c => !c.Macro && c.Name.Length > 0);

    public IEnumerable<CommandEntry> Entries => Actions.Select(c => new CommandEntry("/" + c.Name, Detail(c), false));

    public CustomCommand? Find(string typed) => Find(typed, out _);

    public CustomCommand? Find(string typed, out string after)
    {
        var words = typed.Trim().Split(' ', 2);
        after = words.Length > 1 ? words[1].Trim() : "";
        return
            words[0].StartsWith('/')
            && Actions.FirstOrDefault(c => words[0][1..].Equals(c.Name, StringComparison.OrdinalIgnoreCase)) is { } c
            && !Taken(c.Name)
            ? c
            : null;
    }

    public string? Problem(CustomCommand c, Target t) =>
        c.Macro ? c.TooMuch(null) ?? NotInMacros(c)
        : c.Name.Length == 0 ? "Give it a name first."
        : plugin.Config.Commands.Exists(o => o != c && !o.Macro && o.Name == c.Name) ? $"You already have a /{c.Name}."
        : Taken(c.Name) ? $"/{c.Name} already belongs to the game or a plugin."
        : c.TooMuch(t) ?? CallsAnother(c) ?? (c.IsShortcut ? null : NotInMacros(c));

    // The game plays the lines, and one starting another could go on forever.
    private string? CallsAnother(CustomCommand c)
    {
        var at = c.Lines().FindIndex(l => Find(l) is not null);
        return at < 0 ? null : $"Line {at + 1}: an action can't run another one.";
    }

    private static string? NotInMacros(CustomCommand c)
    {
        var lines = c.Lines();
        var at = lines.FindIndex(l => l.StartsWith('/') && !GameActions.RunsInMacros(l.Split(' ')[0]));
        return at < 0 ? null : $"Line {at + 1}: its plugin doesn't allow {lines[at].Split(' ')[0]} in macros.";
    }

    private readonly Dictionary<string, (bool Missing, DateTime At)> missing = [];

    // A command nothing answers to right now, as when its plugin is off.
    public bool Missing(string line)
    {
        line = line.Trim();
        if (!line.StartsWith('/') || !plugin.Actions.Ready)
            return false;
        var (word, now) = (line.Split(' ')[0], DateTime.UtcNow);
        if (missing.TryGetValue(word, out var had) && now - had.At < TimeSpan.FromSeconds(3))
            return had.Missing;
        if (missing.Count > 300)
            missing.Clear();
        var gone = CommandParser.Parse(word + " ").Kind == CommandParser.Kind.None && Find(word) is null && !plugin.Actions.Taken(word);
        missing[word] = (gone, now);
        return gone;
    }

    public static string? PluginOf(string line) =>
        Svc.Commands.Commands.TryGetValue(line.Trim().Split(' ')[0], out var c) ? PluginIcons.Of(c)?.Name : null;

    public static string Gone(string line, string? from = null) =>
        $"{line.Trim().Split(' ')[0]} isn't there. {(from is null ? "Is its plugin on?" : $"It needs {from}.")}";

    private bool Taken(string name)
    {
        if (registered.Contains("/" + name))
            return false;
        if (looked.Name != name)
            looked = (name, plugin.Actions.Taken("/" + name));
        return looked.Taken;
    }

    // So that they work in the game's macros and in its own chat as well.
    public void Register()
    {
        if (!plugin.Actions.Ready || (registered.Count == 0 && plugin.Config.Commands.Count == 0))
            return;
        var wanted = Actions.Where(c => c.Text.Length > 0).Select(c => "/" + c.Name).ToHashSet();
        foreach (var old in registered.Where(n => !wanted.Contains(n)).ToList())
        {
            Svc.Commands.RemoveHandler(old);
            registered.Remove(old);
        }

        foreach (var name in wanted.Where(n => !registered.Contains(n) && !plugin.Actions.Taken(n)).ToList())
            if (Svc.Commands.AddHandler(name, new CommandInfo(Called) { ShowInHelp = false }))
                registered.Add(name);
    }

    // Targets them first, as most commands act on the target.
    public void RunOn(CustomCommand c, string name, string world, Target t, Action<string> fail) =>
        Svc.Framework.RunOnTick(() =>
        {
            if ((Aim(name, world) ? Run(c, t) : "They aren't nearby any more.") is { } problem)
                fail(problem);
        });

    private void Called(string command, string after)
    {
        if (Find(command) is not { } c)
            return;
        // Playing one would end the macro it is in.
        var problem = !c.IsShortcut && InMacro() ? $"{command} has several lines, so it can't run inside a macro." : null;
        if ((problem ?? Run(c, plugin.Window.Input.Target, after)) is { } said)
            plugin.Window.Input.Fail(said);
    }

    public string? Run(CustomCommand c, Target t, string typed = "")
    {
        if (Problem(c, t) is { } problem)
            return problem;
        if (typed.Length > 0 && !c.TakesText)
            return $"/{c.Name} doesn't take any text.";
        c = c.With(typed.Replace(SoftWrap.Break, ' '));
        if (c.TooMuch(t) is { } more)
            return more;
        if (c.Lines() is [var only] && !c.Waits())
            return plugin.Outbox.Send(only, t);
        if (Locked())
            return "Another macro is still running.";
        var lines = new List<byte[]>();
        foreach (var line in c.Lines())
        {
            var full = plugin.Outbox.Addressed(line, t, out problem);
            if (problem is not null)
                return problem;
            var bytes = plugin.Outbox.Ready(full, t, out problem);
            if (problem is not null)
                return problem;
            lines.Add(bytes);
        }

        Svc.Framework.RunOnTick(() =>
        {
            try
            {
                (Play ?? PlayInGame)(lines);
            }
            catch (Exception e)
            {
                Svc.Log.Error(e, "Could not run an action");
            }
        });
        return null;
    }

    private void PlayInGame(List<byte[]> lines)
    {
        var shell = RaptureShellModule.Instance();
        if (shell == null || shell->MacroLocked || !Svc.ClientState.IsLoggedIn)
            return;
        if (macro == null)
        {
            macro = (RaptureMacroModule.Macro*)NativeMemory.AllocZeroed((nuint)sizeof(RaptureMacroModule.Macro));
            macro->Name.Ctor();
            foreach (ref var line in macro->Lines)
                line.Ctor();
            macro->Name.SetString("Murmur");
        }

        // The game reads up to a zero.
        for (var i = 0; i < macro->Lines.Length; i++)
            macro->Lines[i].SetString(i < lines.Count ? [.. lines[i], 0] : [0]);
        shell->ExecuteMacro(macro);
    }

    public void Dispose()
    {
        foreach (var name in registered)
            Svc.Commands.RemoveHandler(name);
        registered.Clear();
        if (macro == null)
            return;
        macro->Name.Dtor();
        foreach (ref var line in macro->Lines)
            line.Dtor();
        NativeMemory.Free(macro);
        macro = null;
    }
}
