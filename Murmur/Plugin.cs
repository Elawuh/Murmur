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

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/murmur";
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
    private DateTime loadingUntil;
    private readonly LinkCatcher links;
    private DateTime nextCheck;
    private int updateErrors;
    private bool summoned,
        hides;
    private int lastAsked = -10;
    private DateTime away;
    private bool used,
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

    public GameActions Actions { get; }

    public ChatListener Listener { get; }

    public People People { get; } = new();

    public Moodles Moodles { get; } = new();

    public PersonTip PersonTip { get; }
    public PersonCard PersonCard { get; }

    public Alts Alts { get; }

    public Jobs Jobs { get; } = new();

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
    public CatchUpWindow CatchUpWindow { get; }

    public SettingsWindow Settings { get; }

    public Standing Standing { get; } = new();

    public DuelWindow Duel { get; }

    public Bubble Bubble { get; }
    public Absence Absence { get; } = new();

    public ComposeWindow Compose { get; }

    public Renames Renames { get; }
    public NameLengths NameLengths { get; }

    public NameChanges NameChanges { get; }

    public LogWindow Logs { get; }

    public EmoteBack EmoteBack { get; }

    public PartyWatch PartyWatch { get; }

    public Calls Calls { get; }

    public Picture Picture { get; }

    public Spelling Spelling { get; }

    public Mutes Mutes { get; }

    public Online Online { get; }

    public Fonts Fonts { get; private set; }

    public string Character { get; private set; } = "";

    public string PlayerName { get; private set; } = "";

    public string HomeWorld { get; private set; } = "";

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

    // Away in group pose or in a fight, but Enter brings it up.
    private bool Hides =>
        (!Config.ShowInGpose && Svc.ClientState.IsGPosing)
        || (Config.HideInFights && Svc.Condition[ConditionFlag.InCombat] && !Settings.IsOpen);

    // Group pose has a condition of its own that sounds like a cutscene. The game's chat and keys are left alone in here.
    private bool InCutscene =>
        Config.HideInCutscenes
        && !Svc.ClientState.IsGPosing
        && (Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Svc.Condition[ConditionFlag.WatchingCutscene78]);

    private bool WaitsForEnter => Hides && !summoned && ImGui.GetFrameCount() - lastAsked <= 2;

    // The game's chat comes back whenever ours can't show, except while loading and until we have drawn again.
    private bool HidesNative =>
        Config is { HideNative: true, Shown: true }
        && !OtherChatActive
        && Svc.ClientState.IsLoggedIn
        && (Window.Ready || WaitsForEnter || DateTime.Now < loadingUntil);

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
                File.Copy(pi.ConfigFile.FullName, kept, true);
                Svc.Log.Error(e, "The settings could not be read, so they start over. The old ones are in {File}", kept);
            }
        );
        Config = file.Load();
        Config.SplitLock();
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
        using (var game = System.Diagnostics.Process.GetCurrentProcess())
            Mutes = new Mutes(Config.Muted, $"{game.Id}-{game.StartTime.Ticks}");
        Store.Skips = IsMuted;
        Online = new Online(this);
        PairStats = new PairStats(this);
        PreferredSync = new PreferredSync(this);
        EmojiArt = new EmojiRenderer(Path.Combine(pi.AssemblyLocation.DirectoryName!, "Emoji"));
        PluginArt = new BorrowedIcons(Path.Combine(pi.GetPluginConfigDirectory(), "plugin-icons"));
        EmojiArt.DrawPlugin = (from, at, size, alpha) => PluginFace.Draw(this, from, at, size, alpha);
        Fonts = new Fonts(Config);
        HoverFocus = new HoverFocus(() => Config.HoverFocus);
        Watchers = new Watchers(() => Config.Watchers && Character.Length > 0, () => Config.WatchParty);

        PersonTip = new PersonTip(this);
        PersonCard = new PersonCard(this);
        Renames = new Renames(Config.Renames);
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
        Store.Talks = name => UI.Theme.Assigned.Meet(Alts.Main(name), UI.Theme.HasPicked(name));
        Names.Mask.On = Config.HideNames;
        UI.Draw.BarColour = c => Config.NameColours ? Theme.NameColour(Names.Mask.Who(c)) : Theme.Accent;
        Names.Tab = id => Config.Tabs.Find(t => t.Id == id);
        Names.Folder = key => InBar().Find(f => f.Key() == key);
        Names.PluginName = id => Config.PluginNames.GetValueOrDefault(id, id);
        Store.NamesOf = id => [id, Names.PluginName(id)];
        Store.SetTabs(Config.Tabs);
        Store.SetFolders([.. Config.Folders, AllTells]);
        Config.HomeFrom ??= Sources.FromBefore(Config.HomeWithout, Config.HomeTells);
        UseHome();

        ServerBar = new ServerBar(this);
        Window = new ChatWindow(this);
        Previews = new PreviewWindow(this);
        CatchUpWindow = new CatchUpWindow(this);
        Settings = new SettingsWindow(this);
        Start = new StartWindow(this);
        Duel = new DuelWindow(this);
        Compose = new ComposeWindow(this);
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
            if (!m.Quiet)
                Panels.Join(m.Conv);
        };
        Listener.Received += OnTell;
        Listener.Received += Window.OnReceived;
        Listener.Received += Panels.OnReceived;
        Listener.Received += Previews.OnReceived;
        EmoteBack = new EmoteBack(this);
        Listener.Received += EmoteBack.OnReceived;
        Unsent = new Unsent(this);
        Listener.Received += Unsent.OnReceived;
        Listener.Received += Online.OnReceived;
        Listener.Received += Web.OnReceived;
        PartyWatch = new PartyWatch(this);
        Calls = new Calls(this);

        Svc.Commands.AddHandler(
            Command,
            new CommandInfo((_, args) => OnCommand(args))
            {
                HelpMessage =
                    "Show or hide Murmur. \"/murmur config\" opens the settings, \"/murmur logs\" your saved chat, \"/murmur names\" hides or shows player names, \"/murmur through\" lets the mouse through its windows or stops that, \"/murmur reset\" brings its windows back on screen, \"/murmur layout\" and a name switches your popouts, \"/murmur roll\" a death roll with your target.",
            }
        );
        Svc.Framework.Update += OnUpdate;
        pi.UiBuilder.Draw += Draw;
        pi.UiBuilder.OpenMainUi += ToggleShown;
        pi.UiBuilder.OpenConfigUi += Settings.Toggle;
        // ShouldDraw decides about these, so that Enter can still bring it up in group pose.
        pi.UiBuilder.DisableGposeUiHide = pi.UiBuilder.DisableCutsceneUiHide = true;
        pi.UiBuilder.DisableUserUiHide = !Config.HideWithGame;
        History.Prune(Config.HistoryDays, TellDays);
        warmUp = new WarmUp(Actions.Prepare);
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
        SaveDrafts(true);
        if (used)
            SaveQuietly();
        WriteFile();
        if (!file.Finish(TimeSpan.FromSeconds(10)))
            Svc.Log.Warning("The settings are still being saved");
        warmUp.Dispose();
        Svc.Interface.UiBuilder.Draw -= Draw;
        Svc.Interface.UiBuilder.OpenMainUi -= ToggleShown;
        Svc.Interface.UiBuilder.OpenConfigUi -= Settings.Toggle;
        Svc.Commands.RemoveHandler(Command);
        Web.Dispose();
        links.Dispose();
        Older.Forget();
        Openings.Dispose();
        HoverFocus.Dispose();
        Listener.Dispose();
        EmoteBack.Dispose();
        Unsent.Dispose();
        Calls.Dispose();
        Picture.Dispose();
        Online.Dispose();
        PairStats.Dispose();
        Spelling.Dispose();
        Updates.Dispose();
        native.Dispose();
        windows.RemoveAllWindows();
        CloseSearches();
        Logs.Dispose();
        OldChat.Dispose();
        History.Dispose();
        PluginArt.Dispose();
        EmojiArt.Dispose();
        Fonts.Dispose();
    }

    public void Summon()
    {
        if (!Hides)
            return;
        summoned = true;
        away = DateTime.Now;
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
            summoned = false;
            return true;
        }
        // A fight can start in the middle of a sentence.
        if (!hid && IsTyping)
            Summon();
        if (!summoned)
            return false;
        if (Window.InUse || IsTyping)
            away = DateTime.Now;
        else if (DateTime.Now - away > TimeSpan.FromSeconds(2))
            summoned = false;
        return summoned;
    }

    public bool IsMuted(ChatMessage m) => IsMutedPlugin(m) || IsMutedPerson(m);

    private bool IsMutedPlugin(ChatMessage m) =>
        Config.MutedPlugins.Count > 0 && PluginTags.Of(m) is { } from && Config.MutedPlugins.Contains(from.Id);

    public void MutePlugin(string id, bool on)
    {
        Config.MutedPlugins.RemoveAll(p => p == id);
        if (on)
            Config.MutedPlugins.Add(id);
        Previews.Drop(IsMuted);
        Save();
    }

    private bool IsMutedPerson(ChatMessage m) =>
        Mutes.All.Count > 0
        && m.Conv != Convs.Battle
        && (
            (m.Translation is { } t && Mutes.Has(t.Name, t.World))
            || (!m.Mine && m.Name.Length > 0 && Mutes.Has(m.Name, m.World))
            || IsMuted(m.Conv)
        );

    public bool IsMuted(string conv) =>
        Mutes.All.Count > 0 && Convs.IsTell(conv) && Convs.ReplyTarget(conv) is { } t && Mutes.Has(t.Name, t.World);

    public void Mute(string name, string world, TimeSpan? time)
    {
        foreach (var (n, w) in Alts.Everyone(name, world))
        {
            Mutes.Add(n, w, time is { } t ? DateTime.Now + t : null);
            var tell = Convs.Tell(n, w);
            Store.MarkRead(tell);
            Unnoticed.Opened(tell);
            if (Window.View == tell)
                Window.Open(Convs.Home);
            if (TellWindow && Config.Popouts.Remove(tell))
                Svc.Framework.RunOnTick(SyncPopouts);
        }

        Previews.Drop(IsMuted);
        Save();
    }

    public void Unmute(string name, string world)
    {
        var any = false;
        foreach (var (n, w) in Alts.Everyone(name, world))
            any |= Mutes.Remove(n, w);
        if (any)
            Save();
    }

    private void OnSending(string line)
    {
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
            Config.TellPopouts[Character] = OwnTells.Of(Config.Popouts, Config.Docks, shells);
        }

        unsaved = true;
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

    public IReadOnlyList<Moodle> MoodlesOf(string name, string world) =>
        Config.Moodles && !Mutes.Has(name, world) ? Moodles.Want(name, world) : [];

    public Acquaintance About(string name, string world)
    {
        var syncs = PairStats.Of(name, world)?.Syncs ?? [];
        var was = Config.HideNames ? [] : Renames.Before(Core.Alts.Key(name, world)).Select(Core.Alts.Split);
        return new Acquaintance
        {
            Name = name,
            Away = world.Length > 0 && world != HomeWorld,
            Friend = People.IsFriend(name, world),
            Company = People.IsCompany(name, world),
            Tag = Config.HideNames ? "" : People.TagOf(name, world),
            Finder = PairStats.IsFinder(name, world),
            PairedIn = syncs.Count == 0 ? People.SyncedBy(name, world) : "",
            Also = string.Join(", ", Alts.Others(name, world).Select(o => UI.Names.Mask.Name(o.Name))),
            Before = string.Join(
                ", ",
                was.Select(w =>
                    w.Name == name ? w.World
                    : w.World == world ? w.Name
                    : $"{w.Name} on {w.World}"
                )
            ),
            Syncs = syncs,
        };
    }

    public void HideNames(bool on)
    {
        Config.HideNames = on;
        Save();
    }

    private IEnumerable<string> GameWords() =>
        Phrases
            .All.Select(p => p.Text)
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.World>().Where(w => w.IsPublic).Select(w => w.Name.ExtractText()))
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.PlaceName>().Select(p => p.Name.ExtractText()))
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Item>().Select(i => i.Name.ExtractText()))
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Mount>().Select(m => m.Singular.ExtractText()))
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Companion>().Select(m => m.Singular.ExtractText()));

    private IEnumerable<string> KnownWords() =>
        Config.OwnWords.Append(PlayerName).Concat(Store.People.Select(p => p.Name)).Concat(People.Friends).Concat(Jobs.Names.All);

    public bool LearnNames()
    {
        var mask = Names.Mask;
        mask.Learn(PlayerName, true);
        var news = false;
        foreach (var p in Store.People)
            news |= mask.Learn(p.Name, true);
        foreach (var c in Store.Tells)
            if (Convs.ReplyTarget(c) is { } t)
                news |= mask.Learn(t.Name, true);
        foreach (var n in People.Friends)
            news |= mask.Learn(n, true);
        foreach (var p in Svc.Party)
            mask.Learn(p.Name.TextValue, true);
        // Everyone around: only in full, or half the words in a busy city would be covered.
        foreach (var n in Jobs.Names.All)
            mask.Learn(n, false);
        return news;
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
        if (Character.Length == 0 || (!now && IsTyping && DateTime.Now - draftsSaved < TimeSpan.FromSeconds(10)))
            return;
        var all = Config.SaveHistory ? Window.Input.Export() : [];
        if (Config.SaveHistory)
            foreach (var (id, p) in Panels.All)
            foreach (var (prefix, s) in p.Input.Export())
                all[InPanel + id + prefix] = s;
        var had = Config.Drafts.GetValueOrDefault(Character) ?? [];
        if (all.Count == had.Count && all.All(d => had.TryGetValue(d.Key, out var v) && v == d.Value))
            return;
        draftsSaved = DateTime.Now;
        if (all.Count > 0)
            Config.Drafts[Character] = all;
        else
            Config.Drafts.Remove(Character);
        Write();
    }

    private void OnCommand(string args)
    {
        if (args.Trim() is "config" or "settings")
            Settings.Toggle();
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

    public void NeedLetters(string text) => fontChanged |= Fonts.Need(text);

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

    public Panel? PanelFor(Target t) => Panels.For(t.Conv) is { Typing: true } p ? p : null;

    public void SyncPopouts() => Panels.Sync();

    public bool IsPopped(string conv) => Panels.All.ContainsKey(conv);

    // Whether it flashes when something is said there.
    public bool CanFlash(string conv) => Convs.IsTell(conv) ? Config.FlashTells : Config.FlashFor.Contains(conv);

    public bool Flashes(string conv) => Waits(conv) && !(Config.CalmFlash && Busy());

    public Func<bool> Busy = () =>
        Svc.Condition[ConditionFlag.InCombat]
        || Svc.Condition[ConditionFlag.OccupiedInCutSceneEvent]
        || Svc.Condition[ConditionFlag.WatchingCutscene]
        || Svc.Condition[ConditionFlag.WatchingCutscene78];

    // Something there would flash, if not right now.
    public bool Waits(string conv)
    {
        if ((CanFlash(conv) && New(conv)) || Unnoticed.Starred(conv))
            return true;
        // A tab of your own flashes for what is in it.
        if (Convs.IsTab(conv))
        {
            foreach (var c in Config.FlashFor)
                if (New(c))
                    foreach (var kind in Sources.In(c))
                        if (Store.Covers(conv, c, kind))
                            return true;
            foreach (var (c, kind) in Unnoticed.Stars)
                if (Store.Covers(conv, c, kind))
                    return true;
        }

        if (conv == Convs.Home && TellsAtHome && !HidesTells && Config.FlashTells && Store.Tells.Any(New))
            return true;
        // For a favourite in a chat without a tab.
        if (conv == Convs.Home)
            foreach (var (c, kind) in Unnoticed.Stars)
                if (Config.HiddenTabs.Contains(c) && Store.InHome(kind))
                    return true;
        return false;

        bool New(string c) => Store.Unread(c) > 0 || Unnoticed.Has(c);
    }

    // Whether anything flashes in the main window, for while it is minimised.
    public bool AnyFlashes() =>
        Store
            .Tells.Where(_ => !HidesTells)
            .Concat(Config.FlashFor)
            .Concat(Unnoticed.Stars.Select(s => s.Conv))
            .Any(c => !IsPopped(c) && Flashes(c));

    // The last word in that tell is theirs, and it isn't long ago.
    public bool Unanswered(string conv)
    {
        if (!Config.MarkUnanswered || !Convs.IsTell(conv) || Unseen(conv) > 0)
            return false;
        var all = Store.Get(conv);
        for (var i = all.Count - 1; i >= 0; i--)
            if (all[i].Mine || all[i].Type == Dalamud.Game.Text.XivChatType.TellIncoming)
                return !all[i].Mine
                    && DateTime.Now - all[i].Time < TimeSpan.FromDays(1)
                    && !(Config.NoAnswer.TryGetValue(conv, out var until) && all[i].Time <= until)
                    && !IsMuted(conv);
        return false;
    }

    public void NeedsNoAnswer(string conv)
    {
        foreach (var old in Config.NoAnswer.Where(n => DateTime.Now - n.Value > TimeSpan.FromDays(1)).Select(n => n.Key).ToList())
            Config.NoAnswer.Remove(old);
        Config.NoAnswer[conv] = DateTime.Now;
        Save();
    }

    public void SetFavourite(string name, string world, bool on)
    {
        Favourites.Set(name, world, on);
        Save();
    }

    // Where to read it: alerts of a plugin with a tab of its own are only there.
    public string PlaceOf(ChatMessage m) => m.Own.Length > 0 && Config.Tabs.Find(t => t.Has(m.Own)) is { } tab ? tab.Id : m.Conv;

    public void KnowPlugin(Text.PluginIcon from) => Config.PluginNames[from.Id] = from.Name;

    public void OwnTab(Text.PluginIcon from)
    {
        KnowPlugin(from);
        var tab = CustomTab.New(Config.Tabs);
        (tab.Name, tab.Icon, tab.From) = (from.Name, 0xf0f3, [Kind.FromPlugin + from.Id]);
        Config.Tabs.Add(tab);
        TabsChanged();
        Window.Open(tab.Id);
    }

    public void SaveLayout(string name)
    {
        var now = Panels.Layout(name);
        var at = Config.Layouts.FindIndex(l => l.Name == name);
        if (at < 0)
            Config.Layouts.Add(now);
        else
            Config.Layouts[at] = now;
        Save();
    }

    public bool UseLayout(string name)
    {
        if (Config.Layouts.Find(l => l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } layout)
            return false;
        // Not now: the windows may be being drawn.
        Svc.Framework.RunOnTick(() => Panels.Use(layout));
        return true;
    }

    // Unread, or in an open tab you haven't looked at yet.
    public int Unseen(string conv) =>
        conv == Convs.Home && TellsAtHome
            ? (HidesTells ? 0 : Store.Tells.Sum(Unseen))
            : Math.Max(Store.Unread(conv), CanFlash(conv) || Unnoticed.Starred(conv) ? Unnoticed.Count(conv) : 0);

    public void Looking(string view, bool typing)
    {
        // Turning the camera across it is not looking at it.
        if (typing || !(ImGui.IsMouseDown(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right)))
            Unnoticed.Looking((conv, kind) => Store.Covers(view, conv, kind), typing, DateTime.Now);
    }

    private void OnTell(ChatMessage m)
    {
        var favourite =
            !m.Mine && m.Name.Length > 0 && m.Type != Dalamud.Game.Text.XivChatType.StandardEmote && Favourites.Has(m.Name, m.World);
        if (Convs.IsTell(m.Conv) || CanFlash(m.Conv) || favourite || m.Mine)
            Unnoticed.Add(m, DateTime.Now, favourite);
        if (m.Mine)
        {
            CatchUp.Answered(m.Conv);
            Reminders.Forget(m.Conv);
        }
        else if (!m.Quiet && (favourite || m.Mention || Convs.IsTell(m.Conv)))
            CatchUp.Add(m, DateTime.Now);
        if (!Convs.IsTell(m.Conv))
            return;
        if (Config.FlashTaskbar && !m.Mine && !m.Quiet)
            FlashGame();
    }

    public bool IsPopped(ChatMessage m)
    {
        foreach (var (id, p) in Panels.All)
            if ((p.Showing || Panels.Faded(id)) && Store.Covers(id, m.Conv, m.Kind))
                return true;
        return false;
    }

    public void ShowInHome(string what, bool on)
    {
        Config.HomeFrom = Kind.Switch(Config.HomeFrom!, what, on);
        UseHome();
        Older.Forget();
        Previews.Seen(Window.View);
        Save();
    }

    private void UseHome() => Store.SetHome(TellsAtHome ? Config.HomeFrom!.Append(Sources.Tells) : Config.HomeFrom!);

    public void TellTabs(bool on)
    {
        Config.HiddenTabs.RemoveAll(t => t == Sources.Tells);
        if (!on)
        {
            Config.HiddenTabs.Add(Sources.Tells);
            Config.Popouts.RemoveAll(Convs.IsTell);
            if (Convs.IsTell(Window.View))
                Window.Open(Convs.Home);
        }

        UseHome();
        Older.Forget();
        if (TellWindow)
            Panels.Gather();
        Previews.Seen(Window.View);
        Save();
        // Not now: the windows are being drawn.
        Svc.Framework.RunOnTick(SyncPopouts);
    }

    public void ShellsChanged()
    {
        Restyle();
        UseHome();
        TabsChanged();
    }

    public void TabsChanged()
    {
        Store.SetTabs(Config.Tabs);
        Older.Forget();
        Config.Popouts.RemoveAll(id => Convs.IsTab(id) && Names.Tab(id) is null);
        Config.NoTextBox.RemoveAll(id => Convs.IsTab(id) && Names.Tab(id) is null);
        Config.TabOrder.RemoveAll(id => Convs.IsTab(id) && Names.Tab(id) is null);
        foreach (var f in Config.Folders)
            f.Tabs.RemoveAll(id => Convs.IsTab(id) && Names.Tab(id) is null);
        TabFolders.Tidy(Config.Folders);
        if (Convs.IsTab(Window.View) && Names.Tab(Window.View) is null)
            Window.Open(Convs.Home);
        Save();
        // Not now: the window list may be being drawn.
        Svc.Framework.RunOnTick(SyncPopouts);
    }

    // For a log someone else sends: the version, and what they have switched off.
    private string Setup()
    {
        var c = Config;
        var off = new[]
        {
            (c.PairTab, "sync pairs"),
            (c.PairEffects, "animations"),
            (c.Broadcasts, "broadcasts"),
            (c.SyncIcon, "sync icons"),
            (c.Watchers, "targeting"),
            (c.ZoneTab, "nearby"),
            (c.Moodles, "moodles"),
            (c.OnlineDots, "online"),
            (c.BarInChat, "server bar"),
            (c.JobIcons, "job icons"),
            (c.Spelling, "spelling"),
        }.Where(s => !s.Item1);
        return $"Murmur {GetType().Assembly.GetName().Version}, {c.Layout}, {Environment.ProcessorCount} threads, off: {string.Join(", ", off.Select(s => s.Item2))}";
    }

    private string Circumstances() =>
        $"{ImGui.GetIO().Framerate:0} fps, {Panels.All.Count} popouts, chat {(Window.Tucked ? "minimised" : "open")}{(Busy() ? ", busy" : "")}";

    private static string Around() => $"{UI.Screens.Windows} windows{(GameActions.OverGameUi() ? ", over the game's UI" : "")}";

    private void OnUpdate(Dalamud.Plugin.Services.IFramework game)
    {
        // Of the frame before, so what was going on is asked before anything changes.
        var doing =
            HoverFocus.Holds ? Doing.Focus
            : HoverFocus.Pointing ? Doing.Pointing
            : Doing.Nothing;
        using (Cost.Of(Part.Rest))
            Update();
        Cost.Always = Profiling;
        var second = Cost.Frame();
        if (Cost.Always && Cost.On)
            costLog.Frame(second, game.UpdateDelta.TotalMilliseconds, doing, Around);
    }

    private void Update()
    {
        try
        {
            if (DateTime.Now >= nextCheck)
                CheckAll();

            Absence.Update();
            Reminders.Update();
            using (Cost.Of(Part.Browser))
                Web.Update();
            Openings.Update();
            using (Cost.Of(Part.Keys))
                keys.Update();
            TypingSound.Update(IsTyping, Config.TypingSounds, DateTime.Now);
            HoverFocus.Update();
            using (Cost.Of(Part.Watchers))
                Watchers.Update();
            var sides = Side.DrawConditions();
            using (Cost.Of(Part.Moodles))
                Moodles.Update(
                    Config.Moodles && ((sides && Side.Tab.Length > 0) || Panels.Showing(Convs.Around) || Panels.Showing(Convs.Looking))
                );
            using (Cost.Of(Part.Pairs))
                PairStats.Update(
                    Character.Length > 0 && Side.HasPairs,
                    Side.HasPairs && (sides || Panels.Showing(Convs.Pairs)),
                    Side.Shows(SidePanel.Pairs)
                );
            Standing.Update();
            Unsent.Update();
            CatchUp.Update(Config.CatchUp && Standing.Now.Away, Absence.Seen);
            EmoteBack.Update();
            Calls.Update();
            if (!ChatWindow.GameReady)
                loadingUntil = DateTime.Now.AddSeconds(1);
            using (Cost.Of(Part.GameChat))
            {
                GameActions.PlaceGameMenu();
                native.Update(HidesNative);
            }
        }
        catch (Exception e)
        {
            // This runs every frame: say it a few times, not sixty times a second.
            if (updateErrors++ < 3)
                Svc.Log.Error(e, "Update failed");
        }
    }

    private void CheckAll()
    {
        using var _ = Cost.Of(Part.Checks);
        nextCheck = DateTime.Now.AddSeconds(1);
        using (Cost.Slow("character"))
        {
            OtherChatActive = OtherPlugins.IsOn(OtherPlugins.ChatTwo);
            CheckCharacter();
        }

        using (Cost.Of(Part.Saving))
        {
            SaveDrafts();
            if (used && DateTime.Now >= nextQuiet)
            {
                nextQuiet = DateTime.Now.AddMinutes(1);
                SaveQuietly();
            }

            WriteFile();
        }
        if (UI.Theme.Assigned.Changes != coloured)
        {
            coloured = UI.Theme.Assigned.Changes;
            StyleStamp++;
            used = Config.SaveHistory;
        }
        if (Mutes.Expire(DateTime.Now))
            Save();
        using (Cost.Slow("plugin icons"))
            PluginArt.Update();
        if (Config.UpdateNotice)
            using (Cost.Slow("updates"))
                Updates.Update(DateTime.Now);
        if (Character.Length > 0)
            UpdatePeople();
        if (Config.Spelling && (Window.Input.HasText || Panels.All.Values.Any(p => p.Input.HasText)))
            using (Cost.Slow("spelling"))
                Spelling.Refresh();
        using var shellsTook = Cost.Slow("linkshells");
        var shells = Character.Length > 0 ? ReadLinkshells() : [];
        if (!shells.SequenceEqual(joined))
        {
            joined = shells;
            StyleStamp++;
            Svc.Log.Information(
                "Linkshells found: {Local}, cross-world: {Cross}",
                shells.Count(c => c[0] == 'l'),
                shells.Count(c => c[0] == 'c')
            );
        }

        if (Character.Length > 0)
            Shells.Update(shells);
    }

    private void UpdatePeople()
    {
        using var _ = Cost.Of(Part.People);
        using (Cost.Slow("name changes"))
            NameChanges.Update();
        if (Config.OnlineDots)
            using (Cost.Slow("online"))
                Online.Update();
        People.ReadsSync = Config.PairTab || Config.SyncIcon || PreferredSync.Works;
        using (Cost.Slow("friends"))
            if (People.Refresh())
                StyleStamp++;
        if (NameLengths.Refresh())
            StyleStamp++;
        var allJobs = (Config.JobIcons && Config.JobIconsAll) || (Config.JobColours && Config.NameColours);
        if (Config.JobIcons || Config.HideNames || allJobs)
            using (Cost.Slow("jobs"))
                Jobs.Refresh(allJobs);
        if (Config.HideNames && LearnNames())
            StyleStamp++;
        PartyWatch.Update();
    }

    private void CheckCharacter()
    {
        var name = Svc.ClientState.IsLoggedIn && Svc.Player.IsLoaded ? Svc.Player.CharacterName : "";
        var world = name.Length > 0 ? Svc.Player.HomeWorld.ValueNullable?.Name.ExtractText() ?? "" : "";
        var now = name.Length > 0 && world.Length > 0 ? $"{name}@{world}" : "";
        if (now == Character)
            return;
        Shells.LoggedOut();
        Character = now;
        if (now.Length == 0)
        {
            if (Mutes.LoggedOut())
                Save();
            return;
        }

        (PlayerName, HomeWorld) = (name, world);
        // Before there were lists for each character, whoever logs in first keeps what is there.
        if (Config.TellPopouts.Count > 0)
        {
            (Config.TellPopouts.GetValueOrDefault(now) ?? new OwnTells { Shells = Config.ShellsBefore is null ? null : [] }).Use(
                Config.Popouts,
                Config.Docks,
                Renames.Conv
            );
            SyncPopouts();
        }
        else
            used = true;
        RefreshHighlights();
        People.Clear();
        Moodles.Clear();
        PairStats.Clear();
        Online.Clear();
        Unsent.Clear();
        CatchUp.Clear();
        Jobs.Clear();
        Names.Mask.Clear();
        Watchers.Reset();
        PartyWatch.Clear();
        Store.Clear();
        Stars.Open(now);
        NameChanges.LoggedIn();
        UI.Theme.Assigned.Forget();
        Window.Reset();
        foreach (var p in Panels.All.Values)
        {
            p.Input.Reset();
            p.Search.Close();
        }

        if (Config.SaveHistory && Config.Drafts.TryGetValue(now, out var unsent))
        {
            Window.Input.Import(unsent);
            foreach (var (id, p) in Panels.All)
            {
                p.Input.Settled();
                foreach (var (k, s) in unsent)
                    if (k.StartsWith(InPanel + id + "/", StringComparison.Ordinal))
                        p.Input.Give(k[(InPanel + id).Length..], s);
            }
        }

        if (Config.SaveHistory)
        {
            foreach (var m in History.Load(now, Config.LoadLines))
            {
                m.Conv = Renames.Conv(m.Conv);
                Store.Add(m);
            }

            Panels.Forget();
        }

        Web.StartOver();
        SayWhatsNew();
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
            Window.PutBack();
            Panels.PutBack();
            astray.UnionWith([Settings, Duel, Compose, Logs]);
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

    private void Draw()
    {
        if (!ShouldDraw())
            return;
        using var _ = Cost.Of(Part.Rest);
        using (Cost.Of(Part.Layout))
            PrepareDraw();
        using (Fonts.Main.Available ? Fonts.Main.Push() : null)
            windows.Draw();
    }
}
