using System.Collections;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin;
using Dalamud.Plugin.Internal.Types.Manifest;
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
        foreach (
            var (path, i) in new[] { "Lanternfish/1.2.0.0/images", "Teacup/2.0.0.0", "Hourglass/1.0.0.0/res" }.Select((p, i) => (p, i))
        )
        {
            Directory.CreateDirectory(Path.Combine(installed, path));
            File.Copy(emoji[i * 40], Path.Combine(installed, path, i == 2 ? "hourglass_icon.png" : "icon.png"), true);
        }

        PluginIcons.Installed = () => installed;
        var on = ((Fake)(object)Svc.Interface).On;
        on["get_DalamudAssetDirectory"] = _ => new DirectoryInfo(outDir);
        on["GetPlugin"] = a =>
            ((Assembly)a[0]!).GetName().Name switch
            {
                "Lanternfish" => Installed("Lanternfish", "Lanternfish", "1.2.0.0"),
                "Teacup" => Installed("Teacup", "Teacup Timer", "2.0.0.0"),
                "Hourglass" => Installed("Hourglass", "Hourglass", "1.0.0.0"),
                "Quillwork" => Installed("Quillwork", "Quillwork", "0.3.0.0"),
                "Longname" => Installed("Longname", "The Very Longest Plugin Name Anyone Ever Gave a Plugin", "1.0.0.0"),
                _ => null,
            };

        var commands = new Dictionary<string, IReadOnlyCommandInfo>
        {
            ["/zzlantern"] = From("Lanternfish", "Open the lantern list."),
            ["/zztea"] = From("Teacup", "Start a timer, or show how long is left on the one that is running now."),
            ["/zzhour"] = From("Hourglass", "Turn it over."),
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
        Ok("plugin icons: all the commands are listed", items.Count(s => s.Label.StartsWith("/zz")) == 6, items.Count);
        Ok("plugin icons: one kept in images", Icon("/zzlantern") is { Name: "Lanternfish", Picture: { } p0 } && File.Exists(p0));
        Ok("plugin icons: one kept beside the plugin", Icon("/zztea") is { Name: "Teacup Timer", Picture: { } p1 } && File.Exists(p1));
        Ok("plugin icons: one named after the plugin", Icon("/zzhour") is { Picture: { } p2 } && File.Exists(p2));
        Ok("plugin icons: none on this PC", Icon("/zzquill") is { Name: "Quillwork", Picture: null });
        Ok("plugin icons: a command of no plugin has none", Icon("/zzstray") is null);
        Shot("70-plugin-icons");
        TestBorrowedIcons(emoji);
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
        Press(ImGuiKey.Tab);
        Ok("plugin icons: only the command is filled in", Text().Trim() == "/zztea", Text());
        TestPluginPicker();
        Clear();
        TestTrips();
        TestPluginHelp(commands);
        property.SetValue(null, before);
        hideIcons();
    }

    private void TestPluginHelp(Dictionary<string, IReadOnlyCommandInfo> commands)
    {
        var ask = PluginHelp.Ask;
        PluginHelp.Ask = kind =>
            kind == "design" ? ["Autumn Walk", "Ball Gown", "Fishing", "Winter Coat"] : throw new InvalidOperationException("off");
        IReadOnlyCommandInfo lantern(string help) => new CommandInfo(Nothing) { HelpMessage = help };
        commands["/zzlamp"] = lantern(
            "Open the lamp list.\n/zzlamp light|dim → How bright it is\n/zzlamp hang <where> → Hang one up\n/zzlamp settings → Open the settings"
        );
        commands["/zzlm"] = lantern("");
        commands["/zzother"] = lantern("Something else.");
        commands["/glamour"] = lantern("Use its functions.");
        PluginHelp.Forget();
        Clear();
        Type("/zzlamp ");
        Frames(4);
        Ok(
            "help: options open by themselves",
            Items().Select(i => i.Label).SequenceEqual(["light", "dim", "hang <where>", "settings"]),
            string.Join(",", Items().Select(i => i.Label))
        );
        Shot("76-options");
        Type("ha");
        Press(ImGuiKey.Tab);
        Ok("help: Tab fills one in", Text() == "/zzlamp hang ", Text());
        Clear();
        Type("/zzlm di");
        Press(ImGuiKey.Tab);
        Ok("help: a short form has the same options", Text() == "/zzlm dim", Text());
        Clear();
        Type("/zzother ");
        Frames(4);
        Ok("help: other commands don't borrow them", Items().Count == 0, Items().Count);
        Clear();
        Type("/glamour apply ");
        Frames(4);
        Ok("help: Glamourer's designs", Items().Count == 4 && Items()[0].Label == "Autumn Walk", Items().Count);
        Shot("77-designs");
        Type("fis");
        Press(ImGuiKey.Tab);
        Type(" ");
        Frames(4);
        Ok("help: and then who for", Items().Count == 2 && Items()[0].Label == "<me>", string.Join(",", Items().Select(i => i.Label)));
        Press(ImGuiKey.Tab);
        Ok("help: the whole command", Text() == "/glamour apply Fishing | <me>", Text());
        Clear();
        commands["/penumbra"] = lantern("Open it.");
        Type("/penumbra collection base | ");
        Frames(4);
        Ok("help: a plugin that doesn't answer", Items().Count == 0);
        Clear();
        commands["/heels"] = lantern("Open it.");
        Type("/heels livepose speed ");
        Frames(4);
        Type("20");
        Frames(3);
        Ok("help: a number a command takes is typed", Text() == "/heels livepose speed 20", Text());
        Clear();
        Type("/glamour apply ");
        Frames(4);
        Type("3");
        Frames(3);
        Ok("help: and picks where there are only names", Text().StartsWith("/glamour apply Fishing"), Text());
        Clear();
        foreach (var added in new[] { "/zzlamp", "/zzlm", "/zzother", "/glamour", "/penumbra", "/heels" })
            commands.Remove(added);
        PluginHelp.Ask = ask;
        PluginHelp.Forget();
    }

    private void TestTrips()
    {
        var (has, read) = (Murmur.Game.Travel.HasLifestream, Murmur.Game.Travel.Read);
        var on = false;
        Murmur.Game.Travel.HasLifestream = () => on;
        var saved = Murmur.Game.Travel.Saved(("Moonlit Tavern", 57, 8, 5, 0, 10, 0, false, false, ""))!;
        var flat = Murmur.Game.Travel.Saved(("", 57, 111, 12, 1, 0, 7, true, false, ""))!;
        var alias = Murmur.Game.Travel.Saved(("Book Club", 57, 2, 3, 0, 4, 0, false, true, "books"))!;
        Ok("trips: a saved plot", saved is { Label: "Moonlit Tavern", Insert: "Siren Mist w5 p10" }, saved);
        Ok("trips: a flat in the subdivision", flat.Insert == "Siren Shirogane w12 s a7" && flat.Label.Contains("Apartment 7"), flat);
        Ok("trips: its own shortcut", alias.Insert == "books", alias);
        Ok("trips: an address that makes no sense", Murmur.Game.Travel.Saved(("", 57, 3, 5, 0, 10, 0, false, false, "")) is null);
        Suggestion Go(SuggestKind kind, string label, string detail, string insert) => new(kind, label, detail, insert);
        Murmur.Game.Travel.Read = () =>
            new(
                [saved, alias],
                [Go(SuggestKind.World, "Faerie", "Aether", "Faerie"), Go(SuggestKind.World, "Midgardsormr", "Aether", "Midgardsormr")],
                [
                    Go(SuggestKind.Place, "Moraby Drydocks", "Lower La Noscea", "tp Moraby Drydocks"),
                    Go(SuggestKind.Place, "Horizon", "Western Thanalan", "tp Horizon"),
                ],
                []
            );
        plugin.Window.Focus(null, "");
        Frames(3);
        Type("/li m");
        Frames(4);
        Ok("trips: nothing without Lifestream", Items().Count == 0, Items().Count);
        Clear();
        on = true;
        Type("/li ");
        Frames(4);
        Ok("trips: opens by itself", Items().Count > 15 && Items()[0].Label == "mb", Items().Count);
        Shot("74-trips");
        Type("m");
        Frames(4);
        Ok("trips: every kind", Items().Select(i => i.Kind).Distinct().Count() == 4, string.Join(",", Items().Select(i => i.Label)));
        Shot("75-trips-m");
        plugin.HideNames(true);
        Frames(3);
        Ok("trips: saved addresses are hidden with the names", !Paint.Letters().Contains("Tavern"), Paint.Letters());
        plugin.HideNames(false);
        Clear();
        Type("/li fae");
        Press(ImGuiKey.Tab);
        Ok("trips: Tab fills in the world", Text() == "/li Faerie", Text());
        Type(" hor");
        Press(ImGuiKey.Tab);
        Ok("trips: and a place there", Text() == "/li Faerie, tp Horizon", Text());
        Clear();
        Type("/li mist 5 3");
        Frames(3);
        Ok("trips: a ward and plot are typed", Text() == "/li mist 5 3", Text());
        Clear();
        (Murmur.Game.Travel.HasLifestream, Murmur.Game.Travel.Read) = (has, read);
    }

    private void TestPluginPicker()
    {
        var input = plugin.Window.Input;
        Clear();
        Type("half a thought");
        var picker = (Murmur.UI.Picker)input.GetType().GetField("picker", Any)!.GetValue(input)!;
        picker.GetType().GetField("tab", Any)!.SetValue(picker, 4);
        picker.Open();
        Frames(8);
        Ok(
            "plugin commands: listed by plugin",
            Paint.Letters() is var all && all.Contains("/zzhour") && all.Contains("/zztea") && all.Contains("TeacupTimer"),
            Paint.Letters()
        );
        Shot("73-plugin-commands");
        var before = sent.Count;
        var tea = LineOf("/zztea");
        ClickOn(tea.X + 6, tea.Y + 6, 1);
        Frames(4);
        Ok("plugin commands: a right-click keeps one", plugin.Config.CommandKept is ["/zztea"] && Paint.Letters().Contains("Favourites"));
        Shot("73b-plugin-favourites");
        tea = LineOf("/zztea");
        ClickOn(tea.X + 6, tea.Y + 6);
        Frames(4);
        Ok("plugin commands: a click writes it, and sends nothing", Text() == "/zztea " && sent.Count == before && input.Active, Text());
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Z);
        Frames(3);
        Ok("plugin commands: Ctrl+Z brings the words back", Text() == "half a thought", Text());
        plugin.Config.CommandKept.Clear();
        TestWideTabs(picker);
        picker.GetType().GetField("tab", Any)!.SetValue(picker, 0);
    }

    // Longer names stand in for a wider font.
    private void TestWideTabs(Murmur.UI.Picker picker)
    {
        var names = (string[])picker.GetType().GetField("Tabs", Any)!.GetValue(null)!;
        var tab = picker.GetType().GetField("tab", Any)!;
        var real = names.ToArray();
        for (var i = 0; i < names.Length; i++)
            names[i] += "wide";
        tab.SetValue(picker, 0);
        picker.Open();
        Frames(6);
        Shot("73c-wide-tabs");
        var last = LineOf(names[^1]);
        ClickOn(last.X + ImGui.CalcTextSize(names[^1]).X - 2, last.Y + 6);
        Frames(3);
        Ok("plugin commands: the last tab fits in a wider font", (int)tab.GetValue(picker)! == names.Length - 1, tab.GetValue(picker));
        real.CopyTo(names, 0);
        Press(ImGuiKey.Escape);
        Frames(3);
    }

    // Reads Dalamud's own icon store, so this fails when a Dalamud update changes it.
    private void TestBorrowedIcons(string[] emoji)
    {
        const string Id = "5b0c1f0e-3f0a-4d0c-9a51-0d2f6f1c7a10";
        var dalamud = typeof(IDalamudPlugin).Assembly;
        var type = dalamud.GetType("Dalamud.Interface.Internal.Windows.PluginImageCache")!;
        var cache = RuntimeHelpers.GetUninitializedObject(type);
        var field = type.GetField("pluginIconMap", Any)!;
        var map = (IDictionary)Activator.CreateInstance(field.FieldType)!;
        field.SetValue(cache, map);
        var theirs = Texture.Add(1, 1, new byte[4]);
        object Loaded() =>
            Activator.CreateInstance(
                type.GetNestedType("LoadedIcon", Any)!,
                Any | BindingFlags.CreateInstance,
                null,
                [theirs, DateTime.Now],
                null
            )!;

        var on = ((Fake)(object)Svc.Interface).On;
        var before = on["get_InstalledPlugins"];
        IExposedPlugin WithId(string id, string working)
        {
            var p = Installed(id, id, "1.0.0.0");
            var manifest = Fake.Of<ILocalPluginManifest>(("get_WorkingPluginId", _ => Guid.Parse(working)));
            ((Fake)(object)p).On["get_Manifest"] = _ => manifest;
            return p;
        }
        var plugins = new[] { WithId("Quillwork", Id), WithId("Longname", Guid.NewGuid().ToString()) };
        on["get_InstalledPlugins"] = _ => plugins;

        var saved = new List<string>();
        var art = plugin.PluginArt;
        art.Save = (_, file) =>
        {
            File.Copy(emoji[200], file, true);
            saved.Add(Path.GetFileName(file));
            return Task.CompletedTask;
        };
        var asked = new List<string>();
        var realAsk = art.Ask;
        art.Ask = asked.Add;
        art.Update();
        Ok("borrowed icons: nothing before Dalamud's store is there", saved.Count == 0);
        Provide(dalamud, type, cache);
        art.Update();
        Frames(3);
        art.Update();
        Ok(
            "borrowed icons: asks once for each letter on the screen, and for nothing else",
            asked.Order().SequenceEqual(["Longname", "Quillwork"]),
            string.Join(',', asked)
        );
        map[Id] = null;
        art.Update();
        Ok("borrowed icons: one still on its way is left", saved.Count == 0 && art.Of("Quillwork") is null);
        map[Id] = Loaded();
        art.Update();
        Ok("borrowed icons: copied once loaded", saved is ["Quillwork.png"] && File.Exists(art.Of("Quillwork")), string.Join(',', saved));
        map["Longname"] = Loaded();
        art.Update();
        art.Update();
        Ok("borrowed icons: also by name, and each once", saved is ["Quillwork.png", "Longname.png"], string.Join(',', saved));
        Frames(3);
        Shot("70b-borrowed-icons");

        var folder = Path.GetDirectoryName(art.Of("Quillwork"))!;
        using var next = new BorrowedIcons(folder);
        Ok("borrowed icons: still there next time", File.Exists(next.Of("Quillwork")) && next.Of("Teacup") is null);
        var tries = 0;
        next.Loaded = () =>
        {
            tries++;
            throw new MissingFieldException("changed");
        };
        next.Update();
        next.Update();
        Ok("borrowed icons: if Dalamud changes it stops asking and keeps what it has", tries == 1 && next.Of("Quillwork") is not null);
        using var third = new BorrowedIcons(folder);
        third.Save = art.Save;
        saved.Clear();
        var calls = 0;
        third.Ask = _ =>
        {
            calls++;
            throw new MissingMethodException("changed");
        };
        third.Want("Quillwork");
        third.Update();
        Ok("borrowed icons: never asks for one it has", calls == 0);
        third.Want("Teacup");
        third.Want("Lanternfish");
        third.Update();
        Ok("borrowed icons: if it can't be asked, the loaded ones still come", calls == 1 && saved.Count == 2, calls + " " + saved.Count);

        TestAskingDalamud(dalamud, map, realAsk);
        TestClosedIcons(map, folder, Id);
        on["get_InstalledPlugins"] = before;
        theirs.Dispose();
    }

    private void TestClosedIcons(IDictionary map, string folder, string id)
    {
        var closed = false;
        var icon = Fake.Of<IDalamudTextureWrap>(
            ("get_Handle", _ => closed ? throw new ObjectDisposedException("icon") : new Dalamud.Bindings.ImGui.ImTextureID(1UL))
        );
        object Holding() => Activator.CreateInstance(map["Longname"]!.GetType(), icon, DateTime.Now)!;
        map[id] = Holding();
        var saves = 0;
        using var careless = new BorrowedIcons(folder);
        careless.Save = (_, _) =>
        {
            saves++;
            closed = true;
            return Task.CompletedTask;
        };
        careless.Update();
        careless.Update();
        Ok("borrowed icons: stops at the first that saving closes", saves == 1, saves);

        using var next = new BorrowedIcons(folder);
        var others = 0;
        next.Save = (_, _) =>
        {
            others++;
            return Task.CompletedTask;
        };
        next.Update();
        Ok("borrowed icons: a closed one is dropped so Dalamud loads it again", !map.Contains(id) && others == 1, others);
        closed = false;
        map[id] = Holding();
        next.Update();
        Ok("borrowed icons: and is copied once it has", others == 2, others);
    }

    // The store marks an icon as on its way when it is asked; nothing can be fetched here, as it was never started.
    private void TestAskingDalamud(Assembly dalamud, IDictionary map, Action<string> ask)
    {
        var id = Guid.NewGuid();
        var manager = dalamud.GetType("Dalamud.Plugin.Internal.PluginManager")!;
        var local = dalamud.GetType("Dalamud.Plugin.Internal.Types.LocalPlugin")!;
        var manifestType = dalamud.GetType("Dalamud.Plugin.Internal.Types.Manifest.LocalPluginManifest")!;
        var manifest = Activator.CreateInstance(manifestType)!;
        manifestType.GetProperty("InternalName", Any)!.SetValue(manifest, "Inkwell");
        manifestType.GetProperty("WorkingPluginId", Any)!.SetValue(manifest, id);
        var one = RuntimeHelpers.GetUninitializedObject(local);
        local.GetField("manifest", Any)!.SetValue(one, manifest);
        var all = RuntimeHelpers.GetUninitializedObject(manager);
        var gate = manager.GetField("pluginListLock", Any)!;
        gate.SetValue(all, Activator.CreateInstance(gate.FieldType));
        var listField = manager.GetField("installedPluginsList", Any)!;
        var list = (IList)Activator.CreateInstance(listField.FieldType)!;
        list.Add(one);
        listField.SetValue(all, list);
        Provide(dalamud, manager, all);
        ask("Inkwell");
        Ok("borrowed icons: Dalamud takes the question", map.Contains(id.ToString()) && map[id.ToString()] is null, map.Count);
        ask("Nobody");
        Ok("borrowed icons: a plugin it doesn't know is no trouble", map.Count == 3, map.Count);
        list.Clear();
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
