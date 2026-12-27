using System.Collections.ObjectModel;
using System.Reflection;
using System.Reflection.Emit;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Murmur;
using Murmur.Game;
using Murmur.Text;

public sealed unsafe partial class WindowTests
{
    private void TestPluginIcons()
    {
        var installed = Path.Combine(outDir, "installedPlugins");
        var emoji = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Emoji"), "*.png");
        foreach (var (path, i) in new[] { "Lanternfish/1.2.0.0/images", "Teacup/2.0.0.0" }.Select((p, i) => (p, i)))
        {
            Directory.CreateDirectory(Path.Combine(installed, path));
            File.Copy(emoji[i * 40], Path.Combine(installed, path, "icon.png"), true);
        }

        PluginIcons.Installed = () => installed;
        var on = ((Fake)(object)Svc.Interface).On;
        on["get_DalamudAssetDirectory"] = _ => new DirectoryInfo(outDir);
        on["GetPlugin"] = a =>
            ((Assembly)a[0]!).GetName().Name switch
            {
                "Lanternfish" => Installed("Lanternfish", "Lanternfish", "1.2.0.0"),
                "Teacup" => Installed("Teacup", "Teacup Timer", "2.0.0.0"),
                "Quillwork" => Installed("Quillwork", "Quillwork", "0.3.0.0"),
                "Longname" => Installed("Longname", "The Very Longest Plugin Name Anyone Ever Gave a Plugin", "1.0.0.0"),
                _ => null,
            };

        var commands = new Dictionary<string, IReadOnlyCommandInfo>
        {
            ["/zzlantern"] = From("Lanternfish", "Open the lantern list."),
            ["/zztea"] = From("Teacup", "Start a timer, or show how long is left on the one that is running now."),
            ["/zzquill"] = From("Quillwork", "Open the writing desk."),
            ["/zzlong"] = From("Longname", "Does a great many things."),
            ["/zzstray"] = new CommandInfo(Nothing) { HelpMessage = "From nowhere known." },
        };
        var before = Svc.Commands;
        var hideIcons = ShowGameIcons();
        var property = typeof(Svc).GetProperties(Any).Single(p => p.PropertyType == typeof(ICommandManager));
        property.SetValue(
            null,
            Fake.Of<ICommandManager>(("get_Commands", _ => new ReadOnlyDictionary<string, IReadOnlyCommandInfo>(commands)))
        );

        plugin.Window.Focus(null, "");
        Frames(3);
        Clear();
        Type("/zz");
        Frames(4);
        var items = Items();
        PluginIcon? Icon(string command) => items.FirstOrDefault(s => s.Label == command)?.From;
        Ok("plugin icons: all the commands are listed", items.Count(s => s.Label.StartsWith("/zz")) == 5, items.Count);
        Ok("plugin icons: one kept in images", Icon("/zzlantern") is { Name: "Lanternfish", Picture: { } p0 } && File.Exists(p0));
        Ok("plugin icons: one kept beside the plugin", Icon("/zztea") is { Name: "Teacup Timer", Picture: { } p1 } && File.Exists(p1));
        Ok("plugin icons: none on this PC", Icon("/zzquill") is { Name: "Quillwork", Picture: null });
        Ok("plugin icons: a command of no plugin has none", Icon("/zzstray") is null);
        Shot("70-plugin-icons");
        Clear();

        Type("/hu");
        Frames(4);
        items = Items();
        var emotes = items.Where(s => s.Kind == SuggestKind.Emote).ToList();
        Ok("emote icons: every emote has one", emotes.Count > 2 && emotes.All(s => s.Icon != 0), emotes.Count);
        Ok("emote icons: the right one", emotes.First(s => s.Label == "/hug").Icon == plugin.Actions.EmoteOf("/hug")!.Icon);
        Ok("emote icons: not for other commands", items.All(s => s.Kind == SuggestKind.Emote || s.Icon == 0));
        Shot("71-emote-icons");
        Clear();
        Type("/zzt");
        Press(Dalamud.Bindings.ImGui.ImGuiKey.Tab);
        Ok("plugin icons: only the command is filled in", Text().Trim() == "/zztea", Text());
        Clear();
        property.SetValue(null, before);
        hideIcons();
    }

    private static void Nothing(string command, string arguments) { }

    private static IExposedPlugin Installed(string id, string name, string version) =>
        Fake.Of<IExposedPlugin>(("get_InternalName", _ => id), ("get_Name", _ => name), ("get_Version", _ => Version.Parse(version)));

    private static CommandInfo From(string assembly, string help)
    {
        var type = AssemblyBuilder
            .DefineDynamicAssembly(new AssemblyName(assembly), AssemblyBuilderAccess.Run)
            .DefineDynamicModule(assembly)
            .DefineType("Commands", TypeAttributes.Public);
        type.DefineMethod("Run", MethodAttributes.Public | MethodAttributes.Static, typeof(void), [typeof(string), typeof(string)])
            .GetILGenerator()
            .Emit(OpCodes.Ret);
        var run = type.CreateType().GetMethod("Run")!;
        return new CommandInfo(run.CreateDelegate<IReadOnlyCommandInfo.HandlerDelegate>()) { HelpMessage = help };
    }
}
