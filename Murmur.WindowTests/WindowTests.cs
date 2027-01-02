using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Lumina;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using Murmur;
using Action = System.Action;

public sealed unsafe partial class WindowTests(string outDir, string hooks)
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static int W = 900,
        H = 560;
    private int textPx = 17;
    private bool wantsGameFonts;
    private (ImFontPtr Main, ImFontPtr Small)? comic;
    private int fails,
        passes,
        fontTextures;
    private Plugin plugin = null!;
    private readonly List<(string Name, char Sample)> samples = [];
    private Delegate? onChat,
        onUpdate,
        onDraw;
    private readonly List<string> errors = [];
    private readonly List<string> sent = [];
    private string raw = "";
    private readonly List<string> links = [],
        copied = [];
    private readonly Queue<Action> ticks = [];
    private WindowSystem windows = null!;
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

    private void At(string what) => Console.WriteLine($"{clock.Elapsed.TotalSeconds, 5:0.0}s  {what}");

    private void Ok(string what, bool good, object? got = null)
    {
        if (good)
        {
            passes++;
            return;
        }
        fails++;
        Console.WriteLine($"FAIL  {what}{(got is null ? "" : $"  (got: {got})")}");
    }

    public int Run(string part)
    {
        // "sizes:24:1920x1080" is the text height and the screen.
        if (part.Split(':') is ["sizes", var px, var screen])
        {
            (part, textPx) = ("sizes", int.Parse(px));
            (W, H) = (int.Parse(screen.Split('x')[0]), int.Parse(screen.Split('x')[1]));
        }
        Console.OutputEncoding = Encoding.UTF8;
        var game = new GameData(
            Path.Combine(Environment.GetEnvironmentVariable("FFXIV_PATH") ?? @"C:\FINAL FANTASY XIV - A Realm Reborn", "game", "sqpack"),
            new LuminaOptions { PanicOnSheetChecksumMismatch = false }
        );
        wantsGameFonts = part == "fonts";
        Setup(game);
        Murmur.UI.Draw.OpenLink = links.Add;
        Murmur.UI.Draw.OpenFile = links.Add;
        Murmur.UI.Draw.ShowFile = links.Add;
        Murmur.UI.Draw.Copy = copied.Add;
        Murmur.UI.Draw.Paste = () => copied.LastOrDefault() ?? "";
        Murmur.Game.GameLog.Now = () => (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Murmur.Game.GameLog.Count = () => 0;
        Murmur.Game.GameLog.From = _ => [];
        Murmur.Game.UpdateCheck.Fetch = (_, _) => Task.FromResult("[]");
        Murmur.UI.Draw.OpenUpdates = () => { };
        At("stand-ins ready");
        Murmur.Core.WarmUp.Patience = TimeSpan.Zero;
        Plugin.MakeSpeller = () => new PretendSpeller();
        plugin = new Plugin(TakeServices());
        Murmur.UI.ChatInput.Strolls = false;
        // Not for real: a test can say that a sync plugin is on.
        (plugin.PairStats.ReadPaused, plugin.PairStats.ReadAllShells) = (_ => [], _ => []);
        plugin.Roster.Complete = _ => null;
        plugin.Roster.FriendsOpen = () => false;
        (plugin.Roster.Find, plugin.Roster.Ready, plugin.Roster.Ask, plugin.Roster.Read) = (() => [], _ => false, _ => false, _ => []);
        At("plugin started");
        plugin.EmojiArt.Sheet = () => GameIcons.Sheet;
        (firstStart, plugin.Config.Welcome, plugin.Start.IsOpen) = (plugin.Start.IsOpen, false, false);
        plugin.Config.Animate = false; // still pictures, except where this is what is tested
        plugin.Config.TakeKeys = false; // needs the game's keyboard
        plugin.Config.LastVersion = Murmur.Game.WhatsNew.Read().Version;
        plugin.EmojiArt.MakeTexture = (n, b) =>
        {
            for (var i = 0; i < b.Length; i += 4)
                (b[i], b[i + 2]) = (b[i + 2], b[i]);
            return Texture.Add(n, n, b);
        };
        plugin.Outbox.Clean = Encoding.UTF8.GetBytes;
        plugin.Outbox.PlayerFor = _ => null;
        plugin.WorldOf = _ => plugin.HomeWorld;
        plugin.TypingSound.Play = heard.Add;
        plugin.MenuSound.Play = menuHeard.Add;
        plugin.Outbox.Submit = b =>
        {
            raw = Encoding.UTF8.GetString(b);
            sent.Add(new ReadOnlySeString(b).ToMacroString());
        };
        ReplaceGameCalls();
        plugin.Absence.InFront = () => true;
        plugin.Commands.Locked = () => false;
        windows = (WindowSystem)typeof(Plugin).GetField("windows", Any)!.GetValue(plugin)!;
        Frames(3);
        At("first frames drawn");
        if (part is "" or "chat")
            TestChat();
        if (part is "" or "stream")
        {
            TestSpelling();
            TestStream();
            TestEmoteNames();
        }
        if (part is "" or "typing")
        {
            TestTyping();
            TestEmoji();
            TestClearButton();
            TestOutline();
            TestSpaceBefore();
            TestTypingSound();
            TestMenuSound();
            TestScale();
        }
        if (part is "" or "panels")
        {
            TestPanels();
            TestServerBar();
            TestLoading();
            TestKeys();
            TestPluginIcons();
            TestPluginTags();
            TestTranslations();
            TestJobsElsewhere();
            TestHair();
            TestWebPage();
        }
        // Only these, which are in the one below as well.
        if (part == "settings")
        {
            TestSettingsSearch();
            TestSettingsList();
            TestFeatures();
            plugin.Settings.IsOpen = false;
            TestTopTabs();
        }
        if (part is "" or "tools")
        {
            TestToolbar();
            TestPlaces();
            TestCommands();
            TestActions();
            TestCommandWindows();
            TestLineBreaks();
            TestReplyButton();
            TestUnsent();
            TestOlder();
            TestKeptTells();
            TestTwoGames();
            TestCharacters();
            TestShellsPerCharacter();
            TestThemeText();
            TestShareTheme();
            TestSymbols();
            TestChannelColours();
            TestLongLists();
            TestSettingsSearch();
            TestSettingsList();
            TestChatTwoTabs();
            TestHomeChoice();
            TestOwnColours();
            TestEnterOpens();
            TestReload();
            TestSelecting();
            TestTimeInFront();
            TestMentions();
            TestStart();
            TestStartingTells();
            TestMenuPlace();
            TestForeignOutline();
            TestPageLinks();
            TestDamagedSettings();
            TestRenames();
            TestMacros();
            TestTablesAnywhere();
            TestNameLengths();
            TestNicknames();
            TestSideSize();
            TestLogBar();
            TestTwoSides();
            TestOnlineList();
            {
                TestStatus();
                TestMutedLine();
            }
            TestLinedUp();
            TestClickThrough();
            TestSidePopouts();
            TestMeant();
            TestTellSigns();
            TestStars();
            TestRightToLeft();
            TestReopen();
            TestClosedTells();
            TestLetters();
            TestWhatsNew();
            TestUpdates();
            TestTabStyles();
            TestFolders();
            TestManyTells();
            TestTellsAtHome();
            TestPins();
            TestNotes();
            TestChosenWrap();
        }
        if (part is "" or "docking")
        {
            TestDocking();
            TestLayers();
            TestRing();
            TestFlashFor();
            TestWaiting();
        }
        if (part is "fonts")
            TestFonts();
        if (part is "web")
            ShowWebPage();
        if (part is "sizes")
            TakeSizes();
        if (part is "syncs")
        {
            (W, H) = (1114, 706);
            Arrange();
            TestPreferredSync();
        }
        if (part is "overview")
        {
            (W, H) = (1114, 706);
            TakeOverview();
        }
        if (part is "lag" or "" or "typing")
            TestLag();
        if (part is "outline")
            TestOutline();
        if (part is "kept")
            TestKeptTells();
        if (part is "notes")
            TestNotes();
        if (part is "colours")
            TestOwnColours();
        if (part is "manytells")
            TestManyTells();
        if (part is "cats")
            TestCats();
        if (part is "theme")
            TestShareTheme();
        if (part is "names")
            TestNames();
        if (part is "twosides")
            TestTwoSides();
        if (part is "logbar")
            TestLogBar();
        if (part is "online")
            TestOnlineList();
        if (part is "status")
        {
            TestStatus();
            TestMutedLine();
        }
        if (part is "sidesize")
            TestSideSize();
        if (part is "nicknames")
            TestNicknames();
        if (part is "hair")
            TestHair();
        if (part is "reload")
            TestReload();
        if (part is "enter")
            TestEnterOpens();
        if (part is "front")
            TestTimeInFront();
        if (part is "breaks")
            TestLineBreaks();
        if (part is "cost")
        {
            (W, H) = (1114, 706);
            plugin.ForDevs = true;
            TestCost();
            TestSaving();
            TestFirstOpening();
            TestSwitchedOff();
        }
        if (part is "readme")
        {
            (W, H) = (1114, 706);
            TakeReadme();
        }
        At("script done");
        plugin.Save();
        // One from before could still be on its way to the disk.
        ((SettingsFile)plugin.GetType().GetField("file", Any)!.GetValue(plugin)!).Finish(TimeSpan.FromSeconds(10));
        written = 0;
        plugin.Dispose();
        Ok("settings changed at the very end are still saved", written == 1, written);
        Ok("the spell checker is let go", PretendSpeller.Open == 0, PretendSpeller.Open);
        Ok("every texture is released", Texture.Live == fontTextures + 1, Texture.Live);
        Ok("nothing was logged as an error", errors.Count == 0, string.Join("\n", errors.Distinct().Take(6)));
        Console.WriteLine(fails == 0 ? $"All {passes} window checks passed" : $"{fails} failed, {passes} passed");
        return fails;
    }

    private void ClickOn(float x, float y, int button = 0)
    {
        ImGui.GetIO().AddMousePosEvent(x, y);
        Frames(2);
        ImGui.GetIO().AddMouseButtonEvent(button, true);
        Frames(1);
        ImGui.GetIO().AddMouseButtonEvent(button, false);
        Frames(3);
    }

    // With the other sections of that page folded away.
    private void SettingsPage(string name, bool open = false)
    {
        if (open)
        {
            plugin.Settings.IsOpen = true;
            Frames(4);
        }

        ImGui.SetWindowPos("x###MurmurSettings", new Vector2(60, 60));
        plugin.Config.FoldedSettings.Clear();
        foreach (var topic in plugin.Settings.Chapters.Where(c => c.Topics.Any(t => t.Name == name)).SelectMany(c => c.Topics))
            if (topic.Name != name)
                plugin.Config.FoldedSettings.Add(topic.Name);
        plugin.Settings.Go(name);
        Frames(6);
        Ok("settings: found " + name, plugin.Config.FoldedSettings.Count > 0 && Paint.Letters().Contains(name.Replace(" ", "")), name);
    }

    // Opens a menu inside of the one that is open.
    private void Inside(string menu)
    {
        Frames(2);
        var at = Paint.FindLowest(menu) ?? new Vector2(5, 5);
        ClickOn(at.X + 8, at.Y + 6);
        Frames(4);
    }

    private string Text() => (string)plugin.Window.Input.GetType().GetField("text", Any)!.GetValue(plugin.Window.Input)!;

    private IReadOnlyList<Murmur.Text.Suggestion> Items() =>
        ((Murmur.Text.Completer.Result)plugin.Window.Input.GetType().GetField("list", Any)!.GetValue(plugin.Window.Input)!).Items;

    private int List() => Items().Count;

    private void Clear()
    {
        plugin.Window.Input.SetText("", 0);
        Frames(3);
        if (!plugin.Window.Input.Active)
        {
            plugin.Window.Focus(null, "");
            Frames(3);
        }
    }

    private void Type(string s)
    {
        foreach (var c in s)
        {
            ImGui.GetIO().AddInputCharacter(c);
            Frames(1);
        }
        Frames(1);
    }

    private void Press(ImGuiKey k, int times = 1)
    {
        for (var i = 0; i < times; i++)
        {
            ImGui.GetIO().AddKeyEvent(k, true);
            Frames(1);
            ImGui.GetIO().AddKeyEvent(k, false);
            Frames(4);
        }
    }

    private void PressTwice(ImGuiKey k)
    {
        ImGui.GetIO().AddKeyEvent(k, true);
        Frames(1);
        ImGui.GetIO().AddKeyEvent(k, false);
        Frames(1);
    }

    private void Hold(ImGuiKey mod, ImGuiKey modKey, ImGuiKey k)
    {
        var io = ImGui.GetIO();
        io.AddKeyEvent(mod, true);
        io.AddKeyEvent(modKey, true);
        Frames(1);
        Press(k);
        io.AddKeyEvent(mod, false);
        io.AddKeyEvent(modKey, false);
        Frames(1);
    }

    private void Fight(XivChatType type, string text, XivChatRelationKind source, XivChatRelationKind target) =>
        onChat!.DynamicInvoke(
            Fake.Of<IChatMessage>(
                ("get_LogKind", _ => type),
                ("get_Sender", _ => new SeString()),
                ("get_Message", _ => (SeString)text),
                ("get_SourceKind", _ => source),
                ("get_TargetKind", _ => target),
                ("get_Timestamp", _ => (int)DateTimeOffset.Now.ToUnixTimeSeconds())
            )
        );

    private string character = "Wren Halloway";

    private void Say(
        XivChatType type,
        string name,
        SeString text,
        uint world = 63,
        Dalamud.Game.Text.SeStringHandling.BitmapFontIcon mark = default
    )
    {
        // As in game: other players carry a link with their name, your own name is plain text.
        var sender =
            name.Length == 0 ? new SeString()
            : name == "Wren Halloway" ? new SeString().Append(name)
            : new SeString(
                new Dalamud.Game.Text.SeStringHandling.Payloads.PlayerPayload(name, world),
                new Dalamud.Game.Text.SeStringHandling.Payloads.TextPayload(name),
                Dalamud.Game.Text.SeStringHandling.Payloads.RawPayload.LinkTerminator
            );
        if (mark != default)
            sender.Payloads.Insert(0, new Dalamud.Game.Text.SeStringHandling.Payloads.IconPayload(mark));
        var m = Fake.Of<IChatMessage>(
            ("get_LogKind", _ => type),
            ("get_Sender", _ => sender),
            ("get_Message", _ => text),
            ("get_Timestamp", _ => (int)DateTimeOffset.Now.ToUnixTimeSeconds())
        );
        onChat!.DynamicInvoke(m);
    }

    private bool settingsOpen;

    private void Frames(int n)
    {
        for (var i = 0; i < n; i++)
        {
            (step, stepAt) = ("ticks", Environment.TickCount64);
            while (ticks.TryDequeue(out var t))
                t();
            step = "update";
            onUpdate!.DynamicInvoke(Svc.Framework);
            var io = ImGui.GetIO();
            io.DisplaySize = new Vector2(W, H);
            io.DeltaTime = frameTime;
            step = "new frame";
            ImGui.NewFrame();
            step = "prepare";
            var cost = plugin.Cost.Of(Murmur.Core.Part.Rest);
            plugin.PrepareDraw();
            if (plugin.ShouldDraw())
                foreach (var w in windows.Windows.OfType<Window>().ToList())
                    DrawWindow(w);
            // As Dalamud does.
            if (settingsOpen && !plugin.Settings.IsOpen)
                plugin.Settings.OnClose();
            settingsOpen = plugin.Settings.IsOpen;
            plugin.CommandWindows.Update();
            cost.Dispose();
            plugin.MenuSound.Update(plugin.Config.MenuSounds, plugin.OpenWindows);
            step = "render";
            alsoDraw?.Invoke();
            ImGui.Render();
            step = "between frames";
        }
    }

    // Until everything that was said is in the files, however busy the computer is.
    private void Saved()
    {
        var queue = (System.Collections.ICollection)typeof(Murmur.Store.History).GetField("queue", Any)!.GetValue(plugin.History)!;
        SpinWait.SpinUntil(() => queue.Count == 0, 30000);
        Thread.Sleep(400);
    }

    private static string step = "start";
    private static long stepAt = Environment.TickCount64;

    // Says where it is stuck, which is all that is left of a run that never ends.
    private static void Watch()
    {
        new Thread(() =>
        {
            for (var told = 0L; ; Thread.Sleep(1000))
            {
                if (Environment.TickCount64 - stepAt < 12000 || told == stepAt)
                    continue;
                told = stepAt;
                var cpu = Environment.CpuUsage.TotalTime;
                Thread.Sleep(1000);
                Console.WriteLine(
                    $"STUCK in {step}, using {(Environment.CpuUsage.TotalTime - cpu).TotalSeconds:0.0} s of processor per second"
                );
            }
        })
        {
            IsBackground = true,
        }.Start();
    }

    private static void DrawWindow(Window w)
    {
        if (!w.IsOpen || !w.DrawConditions())
            return;
        step = "drawing " + w.WindowName;
        w.PreDraw();
        if (w.Size is { } s)
            ImGui.SetNextWindowSize(s, w.SizeCondition);
        if (w.Position is { } p)
            ImGui.SetNextWindowPos(p, w.PositionCondition);
        if (w.SizeConstraints is { } c)
            ImGui.SetNextWindowSizeConstraints(c.MinimumSize, c.MaximumSize);
        if (w.BgAlpha is { } a)
            ImGui.SetNextWindowBgAlpha(a);
        if (ImGui.Begin(w.WindowName, w.Flags))
            w.Draw();
        ImGui.End();
        w.PostDraw();
    }

    // Waits until what flashes is at its brightest, for a picture.
    private static void Bright() => SpinWait.SpinUntil(() => Murmur.UI.Theme.Pulse() > 0.97f, 2600);

    private void Shot(string name, Func<float, float, Vector3>? behind = null)
    {
        Frames(2);
        At("picture " + name);
        Paint.Save(Path.Combine(outDir, name + ".bmp"), W, H, (x, y) =>
            behind?.Invoke(x, y) ?? new Vector3(0.45f, 0.33f, 0.27f) * (0.75f + (0.25f * MathF.Sin(x / 60f) * MathF.Cos(y / 45f)))
        );
    }

    private void Setup(GameData game)
    {
        Watch();
        var dalamud = typeof(Dalamud.Plugin.IDalamudPlugin).Assembly;
        dalamud.GetType("Dalamud.Utility.ThreadSafety")!.GetMethod("MarkMainThread", Any)!.Invoke(null, null);

        // Game objects read as "not there yet", the way they do on the title screen.
        var nothing = System.Runtime.InteropServices.NativeMemory.AllocZeroed(1 << 20);
        foreach (
            var t in typeof(FFXIVClientStructs.FFXIV.Client.System.Framework.Framework)
                .Assembly.GetTypes()
                .Where(t => t.Name == "Addresses")
        )
            if (t.GetField("Instance", Any)?.GetValue(null) is InteropGenerator.Runtime.Address a)
                a.Value = (nint)nothing;
        GameIcons.Install((byte**)nothing);
        At("main thread marked");
        ImGui.CreateContext();
        At("interface library loaded");
        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.DisplaySize = new Vector2(W, H);
        MapKeys(io);
        var assets = Directory
            .GetDirectories(Path.Combine(hooks, @"..\..\..\dalamudAssets"))
            .First(d => File.Exists(Path.Combine(d, @"UIRes\NotoSansCJKjp-Medium.otf")));
        ushort[] basic =
        [
            0x20,
            0x24F,
            0x2010,
            0x2030,
            0x203B,
            0x203B,
            0x2190,
            0x21FF,
            0x221E,
            0x221E,
            0x25A0,
            0x2662,
            0x2664,
            0x26FF,
            0x2713,
            0x2713,
            0x3000,
            0x30FF,
            0,
        ];
        ushort[] icons = [0xE005, 0xF8FF, 0];
        var hb = System.Runtime.InteropServices.GCHandle.Alloc(basic, System.Runtime.InteropServices.GCHandleType.Pinned);
        var hi = System.Runtime.InteropServices.GCHandle.Alloc(icons, System.Runtime.InteropServices.GCHandleType.Pinned);
        var text = io.Fonts.AddFontFromFileTTF(
            Path.Combine(assets, @"UIRes\NotoSansCJKjp-Medium.otf"),
            textPx,
            null,
            (ushort*)hb.AddrOfPinnedObject()
        );
        foreach (var (files, range, letters) in Murmur.UI.Fonts.Extra)
        {
            var at = System.Runtime.InteropServices.GCHandle.Alloc(range, System.Runtime.InteropServices.GCHandleType.Pinned);
            var more = ImGui.ImFontConfig();
            more.MergeMode = true;
            io.Fonts.AddFontFromFileTTF(Murmur.UI.Fonts.FileOf(files)!, textPx, more, (ushort*)at.AddrOfPinnedObject());
            samples.AddRange(letters);
        }
        var small = io.Fonts.AddFontFromFileTTF(
            Path.Combine(assets, @"UIRes\NotoSansCJKjp-Medium.otf"),
            MathF.Round(textPx * 0.85f),
            null,
            (ushort*)hb.AddrOfPinnedObject()
        );
        var made = 0;
        var icon = io.Fonts.AddFontFromFileTTF(
            Path.Combine(assets, @"UIRes\FontAwesomeFreeSolid.otf"),
            textPx,
            null,
            (ushort*)hi.AddrOfPinnedObject()
        );
        if (wantsGameFonts && Murmur.UI.Fonts.ComicSans is { } file)
        {
            var some = System.Runtime.InteropServices.GCHandle.Alloc(
                Murmur.UI.Fonts.ComicLetters,
                System.Runtime.InteropServices.GCHandleType.Pinned
            );
            var merged = ImGui.ImFontConfig();
            merged.MergeMode = true;
            ImFontPtr Comic(float px)
            {
                var one = io.Fonts.AddFontFromFileTTF(file, px, null, (ushort*)some.AddrOfPinnedObject());
                io.Fonts.AddFontFromFileTTF(
                    Path.Combine(assets, @"UIRes\NotoSansCJKjp-Medium.otf"),
                    px,
                    merged,
                    (ushort*)hb.AddrOfPinnedObject()
                );
                return one;
            }

            comic = (Comic(textPx), Comic(MathF.Round(textPx * 0.85f)));
        }

        if (wantsGameFonts)
            foreach (var size in Fonts)
                GameFonts.Add(game, size, Path.Combine(assets, @"UIRes\NotoSansCJKjp-Medium.otf"), hb.AddrOfPinnedObject());
        io.Fonts.Build();
        for (var i = 0; i < io.Fonts.Textures.Size; i++)
        {
            byte* px;
            int tw,
                th;
            io.Fonts.GetTexDataAsRGBA32(i, &px, &tw, &th);
            var rgba = new Span<byte>(px, tw * th * 4).ToArray();
            GameFonts.Fill(game, i, rgba, tw, th);
            io.Fonts.SetTexID(i, Texture.Add(tw, th, rgba).Handle);
        }

        fontTextures = io.Fonts.Textures.Size;

        At("fonts built");
        GameIcons.Load(game);
        var dmType = dalamud.GetType("Dalamud.Data.DataManager")!;
        var dm = RuntimeHelpers.GetUninitializedObject(dmType);
        foreach (var f in dmType.GetFields(Any))
        {
            if (f.FieldType == typeof(GameData))
                f.SetValue(dm, game);
            if (f.FieldType == typeof(Lumina.Excel.ExcelModule))
                f.SetValue(dm, game.Excel);
        }

        var box = dalamud.GetType("Dalamud.IoC.Internal.ServiceContainer")!;
        Provide(dalamud, box, Activator.CreateInstance(box, true)!);
        Provide(dalamud, dmType, dm);
        var srType = dalamud.GetType("Dalamud.Interface.ImGuiSeStringRenderer.Internal.SeStringRenderer")!;
        var ctor = srType.GetConstructors(Any).First(c => !c.IsStatic);
        Provide(dalamud, srType, ctor.Invoke([dm, null]));

        At("text drawer ready");
        void Set<T>(T v) => typeof(Svc).GetProperties(Any).Single(p => p.PropertyType == typeof(T)).SetValue(null, v);
        object? Log(object?[] a)
        {
            errors.Add(string.Join(" ", a.Select(x => x is object[] o ? string.Join(",", o) : x?.ToString())));
            return null;
        }
        Set(Fake.Of<IPluginLog>(("Error", Log), ("Fatal", Log)));
        Set<IDataManager>(new DataFake(game));
        Set(
            Fake.Of<IClientState>(
                ("get_IsLoggedIn", _ => !loggedOut),
                ("get_IsGPosing", _ => posing),
                ("add_CfPop", a => onPop = (Delegate)a[0]!)
            )
        );
        Set(Fake.Of<ITextureReadbackProvider>());
        Set(
            Fake.Of<IPlayerState>(
                ("get_IsLoaded", _ => true),
                ("get_CharacterName", _ => character),
                ("get_HomeWorld", _ => new Lumina.Excel.RowRef<World>(game.Excel, 63))
            )
        );
        Set(
            Fake.Of<ICommandManager>(
                ("get_Commands", _ => new System.Collections.ObjectModel.ReadOnlyDictionary<
                    string,
                    Dalamud.Game.Command.IReadOnlyCommandInfo
                >(new Dictionary<string, Dalamud.Game.Command.IReadOnlyCommandInfo>())),
                ("AddHandler", _ => true)
            )
        );
        Set(
            Fake.Of<ICondition>(
                ("get_Item", a =>
                    a![0] is Dalamud.Game.ClientState.Conditions.ConditionFlag f
                    && (f == during || (loading && f == Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas))
                )
            )
        );
        Set(Fake.Of<IGameConfig>());
        Set(Fake.Of<IGameGui>(("get_GameUiHidden", _ => gameHidden)));
        (Murmur.Game.GameUi.Up, Murmur.Game.GameUi.HasChat) = (() => hudUp, () => gameChat);
        Set(Fake.Of<IAddonLifecycle>());
        Set(Fake.Of<IKeyState>());
        Set(
            Fake.Of<IObjectTable>(
                ("GetEnumerator", _ => new List<Dalamud.Game.ClientState.Objects.Types.IGameObject>().GetEnumerator()),
                ("get_PlayerObjects", _ => Array.Empty<Dalamud.Game.ClientState.Objects.Types.IBattleChara>())
            )
        );
        Set(Fake.Of<IPartyList>(("GetEnumerator", _ => new List<Dalamud.Game.ClientState.Party.IPartyMember>().GetEnumerator())));
        Set(Fake.Of<ITargetManager>());
        Set<IDtrBar>(bar);
        Set(Fake.Of<IChatGui>(("add_ChatMessageUnhandled", a => onChat = (Delegate)a[0]!), ("add_LogMessage", a =>
                {
                    onLog.Add((Delegate)a[0]!);
                    return null;
                })));
        Set(Fake.Of<IFramework>(("add_Update", a =>
                {
                    onUpdate = (Delegate)a[0]!;
                    missing.AddRange(Missing(onUpdate.Target!));
                    return null;
                }), ("RunOnTick", a =>
                {
                    if (a[0] is Action act)
                        ticks.Enqueue(act);
                    return Task.CompletedTask;
                })));
        Set<ISeStringEvaluator>(new EvaluatorFake(game));
        Set(
            Fake.Of<ITextureProvider>(
                ("GetFromGameIcon", _ => Fake.Of<Dalamud.Interface.Textures.ISharedImmediateTexture>()),
                ("GetFromFile", _ => Fake.Of<Dalamud.Interface.Textures.ISharedImmediateTexture>())
            )
        );
        var icons2 = new Font(icon);
        var atlas = Fake.Of<Dalamud.Interface.ManagedFontAtlas.IFontAtlas>(("NewDelegateFontHandle", a => new Font(
                // Murmur makes its two text fonts in turn, each time the size changes.
                ((Delegate)a[0]!).Method.Name.Contains("Icons")
                    ? icon
                : made++ % 2 == 0 ? text
                : small
            )
            {
                Kind = ((Delegate)a[0]!).Method.Name.Contains("Icons") ? 0 : 2 - (made % 2),
            }), ("BuildFontsAsync", _ =>
            {
                lettersBuilt++;
                return lettersDone;
            }));
        var ui = Fake.Of<Dalamud.Interface.IUiBuilder>(("get_IconFontFixedWidthHandle", _ => icons2), ("add_Draw", a =>
            {
                onDraw = (Delegate)a[0]!;
                missing.AddRange(Missing(onDraw.Target!));
                return null;
            }), ("get_FontAtlas", _ => atlas), ("CreateFontAtlas", _ => atlas));
        var dir = Path.Combine(outDir, "config");
        if (Directory.Exists(dir))
            Directory.Delete(dir, true);
        Set(
            Fake.Of<Dalamud.Plugin.IDalamudPluginInterface>(
                ("Create", _ => GiveServices()),
                ("get_UiBuilder", _ => ui),
                ("GetPluginConfigDirectory", _ => dir),
                ("SavePluginConfig", _ =>
                {
                    written++;
                    return null;
                }),
                ("get_InstalledPlugins", _ => Array.Empty<Dalamud.Plugin.IExposedPlugin>()),
                ("get_AssemblyLocation", _ => new FileInfo(Path.Combine(AppContext.BaseDirectory, "Murmur.dll")))
            )
        );
    }

    // How often the settings file was written.
    private static int written;

    private static readonly Dictionary<PropertyInfo, object?> services = [];

    // Dalamud only fills these in when the plugin asks for it, so nothing may use them before that.
    private static Dalamud.Plugin.IDalamudPluginInterface TakeServices()
    {
        var pi = Svc.Interface;
        foreach (var p in typeof(Svc).GetProperties(BindingFlags.Static | BindingFlags.Public).Where(p => p.CanWrite))
        {
            services[p] = p.GetValue(null);
            p.SetValue(null, null);
        }

        return pi;
    }

    private static object? GiveServices()
    {
        foreach (var (p, o) in services)
            p.SetValue(null, o);
        return null;
    }

    private static void Provide(Assembly dalamud, Type t, object o) =>
        dalamud.GetType("Dalamud.Service`1")!.MakeGenericType(t).GetMethod("Provide", Any)!.Invoke(null, [o]);

    private static void MapKeys(ImGuiIOPtr io)
    {
        io.ConfigFlags |= ImGuiConfigFlags.DockingEnable;
    }
}
