using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.Text;
using Murmur.UI;

namespace Murmur;

public sealed partial class Plugin : IDalamudPlugin
{
    public const string Command = "/murmur";
    private const string InPanel = "panel:";

    public Func<List<string>> ReadLinkshells = GameActions.Linkshells;
    private List<string> joined = [];
    public static Func<ISpeller> MakeSpeller = () => new WindowsSpeller();
    private readonly WindowSystem windows = new("Murmur");
    private readonly KeyTakeover keys;
    private readonly NativeChat native = new();
    private readonly HashSet<Window> astray = [];
    private readonly List<Window> moved = [];
    private bool resetPlaces;
    private DateTime awayUntil;
    private readonly LinkCatcher links;
    private DateTime nextCheck;
    private int updateErrors,
        drawErrors;
    private bool summoned,
        hides;
    private int lastAsked = -10;
    private DateTime leavesAt;
    private bool used,
        loading,
        unsaved;
    private int coloured;
    private readonly SettingsFile file;
    private readonly CostLog costLog;
    private DateTime draftsSaved;
    public ChatInput? Typed;
    public Unnoticed Unnoticed { get; } = new();
    public Stars Stars { get; }
    public Reminders Reminders { get; }
    public Web.WebChat Web { get; }
    public CatchUp CatchUp { get; } = new();
    public Favourites Favourites { get; }

    public Action FlashGame = () => Dalamud.Utility.Util.FlashWindow();

    public Configuration Config { get; }

    public MessageStore Store { get; } = new();

    public History History { get; }

    public Older Older { get; }
    public OldChat OldChat { get; }

    public AutoTranslate Phrases { get; }

    public Outbox Outbox { get; }
    public TypingSound TypingSound { get; } = new();
    public MenuSound MenuSound { get; } = new();

    public GameActions Actions { get; }

    public ChatListener Listener { get; }

    public People People { get; } = new();

    public Moodles Moodles { get; } = new();

    public PersonTip PersonTip { get; }
    public PersonCard PersonCard { get; }

    public Alts Alts { get; }

    public Jobs Jobs { get; } = new();
    public Hair Hair { get; }

    public FrameCost Cost { get; } = new();

    // Loaded from a folder rather than installed: whoever that is works on it.
    public bool ForDevs { get; set; }

    public bool Profiling => Config.Profiling ?? ForDevs;

    public string CostFile { get; }

    public IEnumerable<string> AllLinkshells => Joined([]);

    public IEnumerable<string> Linkshells => Joined(Config.QuietShells);

    private IEnumerable<string> Joined(IEnumerable<string> without) =>
        joined.Except(without).Union(Store.Linkshells).OrderBy(c => c[0] == 'c').ThenBy(c => c[2]);

    public ShellSettings Shells { get; }

    public HoverFocus HoverFocus { get; }

    public Watchers Watchers { get; }

    public SidePanel Side { get; }

    public WatchPopup WatchPopup { get; }

    public Neighbours Neighbours { get; } = new();

    public PairStats PairStats { get; }
    public PreferredSync PreferredSync { get; }

    public ServerBar ServerBar { get; }

    public EmojiRenderer EmojiArt { get; }

    public BorrowedIcons PluginArt { get; }
    public PluginTags PluginTags { get; } = new();

    public ChatWindow Window { get; }

    public PreviewWindow Previews { get; }
    public CommandWindows CommandWindows { get; }
    public CatchUpWindow CatchUpWindow { get; }

    public SettingsWindow Settings { get; }

    public Standing Standing { get; } = new();

    public DuelWindow Duel { get; }

    public Bubble Bubble { get; }
    public Absence Absence { get; } = new();

    public ComposeWindow Compose { get; }
    public Notes Notes { get; }
    public NoteWindow NoteWindow { get; }

    public ActionsWindow ActionEditor { get; }

    public CustomCommands Commands { get; }
    public Cats Cats { get; }

    public GameMacros Macros { get; }

    public OwnButtons Buttons { get; }

    public Renames Renames { get; }
    public Nicknames Nicknames { get; }
    public NameLengths NameLengths { get; }

    public NameChanges NameChanges { get; }

    public LogWindow Logs { get; }

    public EmoteBack EmoteBack { get; }

    public ModdedEmotes ModdedEmotes { get; } = new(() => ReadMods());

    public static Func<Func<Dictionary<uint, ModdedEmotes.Emote>>?> ReadMods = Penumbra.Emotes;

    public PartyWatch PartyWatch { get; }

    public Calls Calls { get; }

    public Picture Picture { get; }

    public Spelling Spelling { get; }

    public Mutes Mutes { get; }

    public Online Online { get; }

    public Roster Roster { get; }

    public Fonts Fonts { get; private set; }

    public string Character { get; private set; } = "";

    public string PlayerName { get; private set; } = "";

    public string HomeWorld { get; private set; } = "";

    // Of someone nearby. Without a world the game takes your own.
    public Func<string, string> WorldOf;

    public IReadOnlyList<string> HighlightWords { get; private set; } = [];

    public bool OtherChatActive
    {
        get;
        private set
        {
            if (value && !field)
                HideChatTwoWarning = false;
            field = value;
        }
    }

    public bool HideChatTwoWarning { get; set; }
    public UpdateCheck Updates { get; }

    // The version to tell about, until that is hidden.
    public string? NewVersion => Config.UpdateNotice && Updates.Newer?.ToString(3) is { } v && v != Config.HiddenUpdate ? v : null;

    public OpenCatcher Openings { get; }

    public StartWindow Start { get; }

    public Panels Panels { get; }

    public Unsent Unsent { get; }

    private bool CanTake => Config.Shown && !OtherChatActive && Svc.ClientState.IsLoggedIn && (Window.Ready || WaitsForEnter);

    public bool TakesInput => Config.TakeKeys && CanTake;

    // With the game's chat hidden, its own box would open where nobody can see it.
    public bool TakesMenus => (Config.TakeKeys || Config.HideNative) && CanTake;

    // Away in group pose, in a fight or in a cutscene with chat, but Enter brings it up.
    private bool Hides =>
        (!Config.ShowInGpose && Svc.ClientState.IsGPosing)
        || (InScene && !Config.StayWithGameChat && GameUi.HasChat())
        || (Config.HideInFights && Svc.Condition[ConditionFlag.InCombat] && !Settings.IsOpen);

    // Enter belongs to the game where it has no chat either.
    private bool InCutscene => InScene && !GameUi.HasChat();

    // Group pose has a condition of its own that sounds like a cutscene.
    private bool InScene =>
        Config.HideInCutscenes
        && !Svc.ClientState.IsGPosing
        && (Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Svc.Condition[ConditionFlag.WatchingCutscene78])
        && !GameUi.Up();

    private bool WaitsForEnter => Hides && !summoned && ImGui.GetFrameCount() - lastAsked <= 2;

    // The game's chat comes back when ours should be there and isn't.
    private bool HidesNative =>
        Config is { HideNative: true, Shown: true }
        && !OtherChatActive
        && (InCutscene || Window.Ready || WaitsForEnter || DateTime.UtcNow < awayUntil);

    // Times when ours is away for a good reason, and until it has been drawn again after them.
    private void CheckAway()
    {
        if (InCutscene || WaitsForEnter || !ChatWindow.GameReady || Svc.GameGui.GameUiHidden)
            awayUntil = DateTime.UtcNow.AddSeconds(1);
    }

    public bool HidesTells => Config.HideNames && Config.HideTells;

    // Tells have no tabs of their own then, and are in Home instead.
    public bool TellsAtHome => Config.HiddenTabs.Contains(Sources.Tells);

    public bool TellWindow => Config.TellWindow && !TellsAtHome;

    public Theme Theme => Theme.Get(Config.Theme);

    public int StyleStamp { get; private set; }

    public ChatInput Box =>
        Panels.All.Values.FirstOrDefault(p => p.Input == Typed && p.Showing && Panels.For(p.Conv) is not null && p.Typing)?.Input
        ?? Window.Input;

    public Plugin(IDalamudPluginInterface pi)
    {
        pi.Create<Svc>();
        ForDevs = pi.IsDev;
        file = new SettingsFile(
            () => pi.GetPluginConfig() as Configuration,
            pi.SavePluginConfig,
            () => pi.ConfigFile is { } f && File.Exists(f.FullName) ? File.GetLastWriteTimeUtc(f.FullName) : null,
            e =>
            {
                var kept = pi.ConfigFile.FullName + ".damaged";
                Svc.Log.Error(e, "The settings could not be read, so they start over. The old ones go to {File}", kept);
                try
                {
                    File.Copy(pi.ConfigFile.FullName, kept, true);
                }
                catch (Exception copying) when (copying is IOException or UnauthorizedAccessException)
                {
                    Svc.Log.Error(copying, "They could not be kept");
                }
            }
        );
        Config = file.Load();
        Config.SplitLock();
        Config.SplitIcons();
        History = new History(Path.Combine(pi.GetPluginConfigDirectory(), "history"), (e, what) => Svc.Log.Error(e, "{What}", what));
        Stars = new Stars(History, (e, what) => Svc.Log.Error(e, "{What}", what));
        Reminders = new Reminders(this);
        Updates = new UpdateCheck(pi.SourceRepository, UpdateCheck.Own);
        Web = new Web.WebChat(this);
        Phrases = new AutoTranslate(Svc.Data.Excel, s => Svc.Evaluator.Evaluate(s).ExtractText());
        Outbox = new Outbox(Phrases);
        Spelling = new Spelling(MakeSpeller, GameWords, e => Svc.Log.Warning(e, "Spelling can't be checked")) { OwnWords = KnownWords };
        if (Config.Spelling)
            Spelling.Use(Config.SpellLanguage);
        Actions = new GameActions(this);
        Outbox.Sending += OnSending;
        Outbox.SpaceIsText = () => Config.SpaceIsText;
        WorldOf = name => GameActions.Nearby(name, "")?.HomeWorld.ValueNullable?.Name.ExtractText() ?? HomeWorld;
        Outbox.Shells = () => joined;
        Outbox.PlayerFor = sign =>
            sign.ToLowerInvariant() is not ("<r>" or "<reply>") ? GameActions.PlayerFor(sign)
            : Actions.ReplyTo() is { } r ? new Target(Chan.Tell, 0, r.Name, r.World)
            : null;
        using (var game = System.Diagnostics.Process.GetCurrentProcess())
        {
            Mutes = new Mutes(Config.Muted, $"{game.Id}-{game.StartTime.Ticks}");
            LoggedInAt = game.StartTime;
        }

        Store.Skips = IsMuted;
        Online = new Online(this);
        Roster = new Roster(this);
        PairStats = new PairStats(this);
        PreferredSync = new PreferredSync(this);
        EmojiArt = new EmojiRenderer(Path.Combine(pi.AssemblyLocation.DirectoryName!, "Emoji"));
        PluginArt = new BorrowedIcons(Path.Combine(pi.GetPluginConfigDirectory(), "plugin-icons"));
        EmojiArt.DrawPlugin = (from, at, size, alpha) => PluginFace.Draw(this, from, at, size, alpha);
        Fonts.Expect(Config.Letters);
        Fonts = new Fonts(Config);
        HoverFocus = new HoverFocus(() => Config.HoverFocus);
        Watchers = new Watchers(() => Config.Watchers && Character.Length > 0, () => Config.WatchParty);

        PersonTip = new PersonTip(this);
        PersonCard = new PersonCard(this);
        Renames = new Renames(Config.Renames);
        Nicknames = new Nicknames(Config.Nicknames);
        NameLengths = new NameLengths(this);
        NameChanges = new NameChanges(this);
        Alts = new Alts(Config.Alts, Renames);
        Shells = new ShellSettings(this);
        CostFile = Path.Combine(pi.GetPluginConfigDirectory(), "performance.txt");
        costLog = new CostLog(Cost, CostFile, Circumstances, Setup);
        Favourites = new Favourites(Config.Favourites, Alts);
        ChatTwoFile = Path.Combine(Path.GetDirectoryName(pi.GetPluginConfigDirectory()) ?? "", "ChatTwo.json");
        OldChat = new OldChat(Path.GetDirectoryName(pi.GetPluginConfigDirectory()) ?? "", History, (e, what) =>
            Svc.Log.Error(e, "{What}", what)
        );
        Older = new Older(Store, History, Renames, () => Config.SaveHistory ? Character : "", id => Config.Tabs.Find(t => t.Id == id));
        UI.Theme.Main = Alts.Main;
        UI.Theme.Use(Config);
        UI.Theme.Assigned = new NameColours(Config.NamePlaces);
        Hair = new Hair(Config.Hair);
        UI.Theme.Hair = Hair.Of;
        Store.Talks = name => UI.Theme.Assigned.Meet(Alts.Main(name), UI.Theme.HasPicked(name));
        Names.Mask.On = Config.HideNames;
        UI.Draw.BarColour = c => Config.NameColours ? Theme.NameColour(Names.Mask.Who(c)) : Theme.Accent;
        Names.Nickname = Nicknames.Of;
        Names.WithName = () => Config.NameWithNickname;
        Names.WantsOnButton = t => t.Chan == Chan.FreeCompany ? Config.CompanyOnButton : Config.ShellOnButton;
        Names.WantsOnTab = () => Config.CompanyOnTab;
        Names.WantsInBox = t => t.Chan == Chan.FreeCompany ? Config.CompanyInBox : Config.ShellInBox;
        Names.Tab = id => Config.Tabs.Find(t => t.Id == id);
        Names.Folder = key => InBar().Find(f => f.Key() == key);
        Names.PluginName = id => Config.PluginNames.GetValueOrDefault(id, id);
        Store.NamesOf = id => [id, Names.PluginName(id)];
        Store.SetTabs(Config.Tabs);
        Store.SetFolders([.. Config.Folders, AllTells]);
        Config.HomeFrom ??= Sources.FromBefore(Config.HomeWithout, Config.HomeTells);
        if (Config.EnterLast)
            Config.EnterOpens.TryAdd("", Configuration.LastWindow);
        Config.EnterLast = false;
        UseHome();

        ServerBar = new ServerBar(this);
        (Commands, Macros, Buttons, Cats) = (new CustomCommands(this), new GameMacros(this), new OwnButtons(this), new Cats(this));
        Window = new ChatWindow(this);
        Previews = new PreviewWindow(this);
        CommandWindows = new CommandWindows(this);
        CatchUpWindow = new CatchUpWindow(this);
        Settings = new SettingsWindow(this);
        Start = new StartWindow(this);
        Duel = new DuelWindow(this);
        Compose = new ComposeWindow(this);
        (Notes, NoteWindow) = (new Notes(this), new NoteWindow(this));
        ActionEditor = new ActionsWindow(this);
        Logs = new LogWindow(this);
        Picture = new Picture(this);
        Bubble = new Bubble(this);
        Side = new SidePanel(this);
        WatchPopup = new WatchPopup(this);
        Watchers.Noticed += (name, world) =>
        {
            if (!Mutes.Has(name, world))
                WatchPopup.Add(name, world);
        };
        windows.AddWindow(Window);
        windows.AddWindow(Bubble);
        windows.AddWindow(Side);
        windows.AddWindow(WatchPopup);
        windows.AddWindow(Previews);
        windows.AddWindow(CatchUpWindow);
        windows.AddWindow(Settings);
        windows.AddWindow(Start);
        windows.AddWindow(Duel);
        windows.AddWindow(Compose);
        windows.AddWindow(NoteWindow);
        windows.AddWindow(Logs);
        Panels = new Panels(this, windows);
        SyncPopouts();

        keys = new KeyTakeover(this);
        links = new LinkCatcher(this);
        Openings = new OpenCatcher(this);
        Listener = new ChatListener(this);
        Store.Closed = Config.ClosedTells;
        Listener.Received += m =>
        {
            if (m is { Mine: false, Name.Length: > 0 } && Renames.Taken(Core.Alts.Key(m.Name, m.World)))
                Alts.Changed();
            if (m is { Mine: false, Conv: Convs.Company, World.Length: > 0 })
                People.Heard(m.Name, m.World);
            if (!m.Quiet && !Store.Closed.ContainsKey(m.Conv))
                Panels.Join(m.Conv);
        };
        Listener.Received += OnTell;
        Listener.Received += Window.OnReceived;
        Listener.Received += Panels.OnReceived;
        // These only mark what is new. A preview for each would be too much.
        Listener.CaughtUp += m =>
        {
            if (!m.Quiet && !Store.Closed.ContainsKey(m.Conv))
                Panels.Join(m.Conv);
        };
        Listener.CaughtUp += OnTell;
        Listener.CaughtUp += Window.OnReceived;
        Listener.CaughtUp += Panels.OnReceived;
        Listener.Received += Previews.OnReceived;
        Listener.Received += OpenFor;
        EmoteBack = new EmoteBack(this);
        Listener.Received += EmoteBack.OnReceived;
        Unsent = new Unsent(this);
        Listener.Received += Unsent.OnReceived;
        Listener.Received += Online.OnReceived;
        Listener.Received += Web.OnReceived;
        PartyWatch = new PartyWatch(this);
        Calls = new Calls(this);

        PluginHelp.Layouts = () => Config.Layouts.Select(l => l.Name);
        Svc.Commands.AddHandler(Command, new CommandInfo((_, args) => OnCommand(args)) { HelpMessage = Help });
        pi.UiBuilder.OpenMainUi += ToggleShown;
        pi.UiBuilder.OpenConfigUi += Settings.Toggle;
        // ShouldDraw decides about these, so that Enter can still bring it up in group pose.
        pi.UiBuilder.DisableGposeUiHide = pi.UiBuilder.DisableCutsceneUiHide = true;
        pi.UiBuilder.DisableUserUiHide = !Config.HideWithGame;
        History.Prune(Config.HistoryDays, TellDays);
        warmUp = new WarmUp(Actions.Prepare);
        native.Hides = () => HidesNative;
        // Last of all: this runs beside the game, which may draw right away.
        Svc.Framework.Update += OnUpdate;
        pi.UiBuilder.Draw += Draw;
    }

    private int TellDays => Config.TellsApart ? Config.TellDays : Config.HistoryDays;

    // What other chat plugins saved for whoever is logged in.
    public string ChatTwoFile { get; }

    // Returns how it went.
    public string CopyChatTwoTabs()
    {
        try
        {
            var added = ChatTwoTabs.Add(Config.Tabs, ChatTwoTabs.Read(File.ReadAllText(ChatTwoFile)));
            if (added == 0)
                return "There was nothing new to copy.";
            TabsChanged();
            return added == 1 ? "1 tab copied." : $"{added} tabs copied.";
        }
        catch (Exception e)
            when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            Svc.Log.Warning(e, "Could not read the tabs of Chat 2");
            return "That didn't work. The Dalamud log says why.";
        }
    }

    public void ImportOldChat()
    {
        if (Character.Length == 0)
            return;
        var worlds = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.World>();
        OldChat.Start(
            new OldChat.Me(Svc.Player.ContentId, PlayerName, HomeWorld)
            {
                WorldName = id => worlds.GetRowOrDefault(id)?.Name.ExtractText() ?? "",
                Resolve = body =>
                    MessageText.Resolve(body, s => Svc.Framework.RunOnFrameworkThread(() => Svc.Evaluator.Evaluate(s)).Result),
                // What one of them is too old for goes when the days are tidied.
                From = Config.HistoryDays > 0 && TellDays > 0 ? History.From(Math.Max(Config.HistoryDays, TellDays)) : default,
            }
        );
    }

    public void CloseSearches()
    {
        Window.Search.Close();
        foreach (var p in Panels.All.Values)
            p.Search.Close();
    }

    public void Dispose()
    {
        Svc.Framework.Update -= OnUpdate;
        Svc.Interface.UiBuilder.Draw -= Draw;
        Svc.Interface.UiBuilder.OpenMainUi -= ToggleShown;
        Svc.Interface.UiBuilder.OpenConfigUi -= Settings.Toggle;
        Svc.Commands.RemoveHandler(Command);
        End(SaveEverything);
        End(warmUp.Dispose);
        End(Web.Dispose);
        End(links.Dispose);
        End(Older.Forget);
        End(Openings.Dispose);
        End(HoverFocus.Dispose);
        End(Listener.Dispose);
        End(EmoteBack.Dispose);
        End(Unsent.Dispose);
        End(Commands.Dispose);
        End(Calls.Dispose);
        End(Picture.Dispose);
        End(Online.Dispose);
        End(PairStats.Dispose);
        End(Spelling.Dispose);
        End(Updates.Dispose);
        End(native.Dispose);
        End(windows.RemoveAllWindows);
        End(CloseSearches);
        End(Logs.Dispose);
        End(OldChat.Dispose);
        End(History.Dispose);
        End(PluginArt.Dispose);
        End(EmojiArt.Dispose);
        End(Fonts.Dispose);
    }

    // What is left running after one that fails would still be there when Murmur is loaded again.
    private static void End(Action step)
    {
        try
        {
            step();
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Could not stop {What}", step.Method.DeclaringType?.Name ?? "something");
        }
    }

    private void SaveEverything()
    {
        SaveDrafts(true);
        if (KeepTells() || used)
            SaveQuietly();
        WriteFile();
        if (!file.Finish(TimeSpan.FromSeconds(10)))
            Svc.Log.Warning("The settings are still being saved");
    }

    public void Summon()
    {
        if (!Hides)
            return;
        summoned = true;
        StayFor(Config.StaysOpen);
    }

    private void StayFor(float seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        leavesAt = leavesAt > until ? leavesAt : until;
    }

    // A message in one of the channels that open it, with time to read it.
    private void OpenFor(ChatMessage m)
    {
        if (m.Mine || m.Quiet || !Config.OpensFor.Contains(m.Source) || (HidesTells && Convs.IsTell(m.Conv)))
            return;
        Summon();
        StayFor(Math.Max(Config.StaysOpen, Config.PreviewSeconds));
    }

    public bool ShouldDraw()
    {
        if (InCutscene)
            return false;
        lastAsked = ImGui.GetFrameCount();
        var hid = hides;
        hides = Hides;
        if (!hides)
        {
            (summoned, leavesAt) = (false, default);
            return true;
        }
        // A fight can start in the middle of a sentence.
        if (!hid && IsTyping)
            Summon();
        if (!summoned)
            return false;
        if (Window.InUse || IsTyping)
            StayFor(Config.StaysOpen);
        else if (Config.StaysOpen > 0 && DateTime.UtcNow > leavesAt)
            summoned = false;
        return summoned;
    }

    private void OnSending(string line)
    {
        CommandWindows.Sent(line);
        if (Outbox.IsCommand(line) && Actions.EmoteOf(line) is { } emote)
        {
            Habits.Use(Config.EmoteUse, emote.Command, DateTime.Now);
            used = true;
        }
        else
            foreach (var e in Emoji.Names(line))
            {
                Habits.Use(Config.EmojiUse, e, DateTime.Now);
                used = true;
            }
    }

    // Colours given out and what is used most can wait. In a busy place there is something new every second.
    private DateTime nextQuiet;
    private readonly WarmUp warmUp;

    public bool WarmedUp => warmUp.Done;

    // Once started it never waits again.
    private bool Starting => starting &= warmUp.Holds;

    private bool starting = true;

    public void SaveQuietly()
    {
        used = false;
        Write();
    }

    private void Write()
    {
        if (Character.Length > 0)
        {
            Shells.Keep();
            var shells = Shells.Now is { Count: > 0 } now ? now.ToDictionary() : Config.TellPopouts.GetValueOrDefault(Character)?.Shells;
            var open = Config.TellPopouts.GetValueOrDefault(Character)?.Open;
            Config.TellPopouts[Character] = OwnTells.Of(Config.Popouts, Config.Docks, shells);
            Config.TellPopouts[Character].Open = open;
            KeepTells();
        }

        if (!Config.SaveHistory)
            foreach (var o in Config.TellPopouts.Values)
                o.Open = null;
        unsaved = true;
    }

    // Returns whether that changed anything.
    private bool KeepTells()
    {
        if (!Config.SaveHistory || loading || !Config.TellPopouts.TryGetValue(Character, out var own))
            return false;
        var now = Store.OpenTells();
        if (own.Open is { } was && was.Count == now.Count && now.All(t => was.TryGetValue(t.Key, out var at) && at == t.Value))
            return false;
        own.Open = now;
        return true;
    }

    // Writing the file holds up the game for a moment, so several changes in the same second go together.
    private void WriteFile()
    {
        if (!unsaved)
            return;
        unsaved = false;
        file.SaveLater(Config, e => Svc.Log.Error(e, "The settings could not be saved"));
        Cost.Note("settings written");
    }

    public void Save()
    {
        if (Config.HideNames != Names.Mask.On)
        {
            Names.Mask.On = Config.HideNames;
            if (Config.HideNames && Character.Length > 0)
            {
                Jobs.Refresh();
                LearnNames();
            }
        }

        StyleStamp++;
        SavePlaces();
    }

    // For what doesn't change how messages look, or all of them would be laid out again.
    public void SavePlaces()
    {
        if (HidesTells)
        {
            if (Convs.IsTell(Window.View))
                Window.Open(Convs.Home);
            Previews.DropTells();
        }

        FoldersChanged();
        Write();
    }

    private static readonly TabFolder AllTells = new() { Id = Convs.Tells, Tabs = [Convs.AnyTell] };

    // The folders of the main window. Tells that are in one of your own stay there.
    public List<TabFolder> InBar()
    {
        if (!Config.TellFolder || HidesTells || TellsAtHome)
            return Config.Folders;
        Config.Tells.Tabs = Store.Tells.Where(t => TabFolders.Of(Config.Folders, t) is null).ToList();
        return [.. Config.Folders, Config.Tells];
    }

    private void FoldersChanged()
    {
        // What was read from further back belonged to other tabs.
        if (Store.SetFolders([.. Config.Folders, AllTells]))
        {
            Older.Forget();
            StyleStamp++;
        }
        if (Convs.IsFolder(Window.View) && Names.Folder(Window.View) is null)
            Window.Open(Convs.Home);
    }

    public void Restyle()
    {
        UI.Theme.Use(Config);
        StyleStamp++;
    }

    private bool IsTyping => Window.Input.Active || Panels.All.Values.Any(p => p.Input.Active);

    private void SaveDrafts(bool now = false)
    {
        if (Character.Length == 0 || (!now && IsTyping && DateTime.UtcNow - draftsSaved < TimeSpan.FromSeconds(10)))
            return;
        var all = Config.SaveHistory ? Window.Input.Export() : [];
        if (Config.SaveHistory)
            foreach (var (id, p) in Panels.All)
            foreach (var (prefix, s) in p.Input.Export())
                all[InPanel + id + prefix] = s;
        var had = Config.Drafts.GetValueOrDefault(Character) ?? [];
        if (all.Count == had.Count && all.All(d => had.TryGetValue(d.Key, out var v) && v == d.Value))
            return;
        draftsSaved = DateTime.UtcNow;
        if (all.Count > 0)
            Config.Drafts[Character] = all;
        else
            Config.Drafts.Remove(Character);
        Write();
    }

    // One on each line, which is how the suggestions read it as well.
    public const string Help = """
        Show or hide Murmur
        /murmur config → Settings
        /murmur help → Features, commands and tips
        /murmur actions → Actions, macros and buttons
        /murmur logs → Your saved chat
        /murmur note → Write a note and pin it
        /murmur names → Hide or show player names
        /murmur through → Click through its windows, or stop that
        /murmur roll → Death roll with your target
        /murmur reset → Bring its windows back on screen
        /murmur start → The welcome window
        With a layout's name, "/murmur layout Raid" switches to it.
        """;

    private void OnCommand(string args)
    {
        if (args.Trim() is "config" or "settings")
            Settings.Toggle();
        else
            Run(args);
    }

    public void Run(string args)
    {
        if (args.Trim() is "config" or "settings")
            Settings.OpenPages();
        else if (args.Trim() is "help" or "about")
            Settings.OpenHelp();
        else if (args.Trim() is "names")
            HideNames(!Config.HideNames);
        else if (args.Trim() is "through")
        {
            Config.ClickThroughAll(!Config.ClickThrough && Config.Docks.TrueForAll(d => !d.ClickThrough));
            SaveQuietly();
        }
        else if (args.Trim() is "start")
            Start.IsOpen = true;
        else if (args.Trim() is "reset")
            ResetPlaces();
        else if (args.Trim() is "log" or "logs")
            Logs.OpenLogs();
        else if (args.Trim() is "actions" or "commands")
            ActionEditor.Open();
        else if (args.Trim() is "note" or "notes")
            NoteWindow.Open();
        else if (args.Trim().StartsWith("note ", StringComparison.OrdinalIgnoreCase))
            Notes.Add(args.Trim()[5..].Trim());
        else if (args.Trim() is "roll" or "deathroll")
            Duel.Open();
        else if (args.Trim().StartsWith("layout ", StringComparison.OrdinalIgnoreCase))
        {
            if (!UseLayout(args.Trim()[7..]))
                Window.Input.Fail("There is no layout with that name");
        }
        else
            ToggleShown();
    }

    public void ToggleShown()
    {
        if (Config.Shown && Window.Away)
        {
            Window.Untuck();
            return;
        }

        Config.Shown = !Config.Shown;
        SavePlaces();
    }

    // Asked for while windows are being drawn, and the ones still to come use the old font. So it changes before the next frame.
    public void RebuildFont() => fontChanged = true;

    public void NeedLetters(string text)
    {
        if (!Fonts.Need(text))
            return;
        Config.Letters = [.. Fonts.Needed];
        SaveQuietly();
    }

    private void NewFont()
    {
        fontChanged = false;
        var old = Fonts;
        Fonts = new Fonts(Config);
        old.Dispose();
        Window.KeepOnScreen();
    }

    private bool fontChanged;

    public void RefreshHighlights()
    {
        var words = Config.HighlightWords.Where(w => w.Trim().Length > 0).Select(w => w.Trim()).ToList();
        if (Config.HighlightMyName && PlayerName.Length > 0)
            words.Add(PlayerName.Split(' ')[0]);
        HighlightWords = words;
    }

    // Once for each version, and not to someone who only just started using it.
    private void SayWhatsNew()
    {
        var news = WhatsNew.Read();
        if (Config.LastVersion == news.Version)
            return;
        if (Config.UpdateNotes && !Config.Welcome)
            Listener.Put(news.Message());
        Config.LastVersion = news.Version;
        Save();
    }

    public void PrepareDraw()
    {
        if (fontChanged)
            NewFont();
        Fonts.Update();
        UI.Draw.SmallFont = Fonts.Small;
        UI.Draw.IconFont = Fonts.Icons;
        EmojiArt.FriendColour = Theme.Colour(Convs.Party);
        EmojiArt.CompanyColour = Theme.Colour(Convs.Company);
        EmojiArt.SyncColour = Theme.Link;
        EmojiArt.LightlessColour = Theme.Lightless;
        EmojiArt.OnColour = Theme.On;
        Panels.Update();
        PutBack();
    }

    // For when a smaller screen left something out of reach.
    public void ResetPlaces() => resetPlaces = true;

    // The windows that are closed follow when they are opened.
    private void PutBack()
    {
        foreach (var w in moved)
            (w.Position, w.PositionCondition) = (null, ImGuiCond.None);
        moved.Clear();
        if (resetPlaces)
        {
            Config.BubbleAt = null;
            Side.PutBack();
            Window.PutBack();
            Panels.PutBack();
            astray.UnionWith([Settings, Duel, Compose, NoteWindow, Logs]);
            resetPlaces = false;
            SaveQuietly();
        }

        moved.AddRange(astray.Where(w => w.IsOpen && w.DrawConditions()));
        var view = ImGui.GetMainViewport();
        for (var i = 0; i < moved.Count; i++)
            (moved[i].Position, moved[i].PositionCondition) = (
                view.Pos + (view.Size * 0.15f) + new Vector2(UI.Draw.Px(28) * i),
                ImGuiCond.Always
            );
        astray.ExceptWith(moved);
    }

    public int OpenWindows
    {
        get
        {
            static int One(Window w) => w.IsOpen ? 1 : 0;
            return One(Settings) + One(Start) + One(Duel) + One(Compose) + One(NoteWindow) + One(Logs);
        }
    }

    // Dalamud stops drawing a plugin that lets an error out, and then the chat is gone.
    private void Draw()
    {
        try
        {
            if (!Starting && ShouldDraw())
                DrawWindows();
        }
        catch (Exception e)
        {
            if (drawErrors++ < 3)
                Svc.Log.Error(e, "Could not draw the windows");
        }
    }

    private void DrawWindows()
    {
        using var _ = Cost.Of(Part.Rest);
        try
        {
            using (Cost.Of(Part.Layout))
                PrepareDraw();
        }
        catch (Exception e)
        {
            if (drawErrors++ < 3)
                Svc.Log.Error(e, "Could not prepare the windows");
        }

        using (Fonts.Main.Available ? Fonts.Main.Push() : null)
            windows.Draw();
        CommandWindows.Update();
        MenuSound.Update(Config.MenuSounds, OpenWindows);
    }
}
