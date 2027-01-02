using Dalamud.Configuration;
using Murmur.Core;
using Newtonsoft.Json;

namespace Murmur;

public enum Layout
{
    Blocks,
    Rows,
}

[Serializable]
public enum BattleScope
{
    Off,
    Mine,
    Party,
    Everyone,
}

[Serializable]
public enum RoomLeft
{
    Off,
    Number,
    Bar,
}

// What is being written, above the text box as it will look.
public enum PreviewWhen
{
    Changed,
    Always,
    Off,
}

public enum SendKey
{
    Ctrl,
    Shift,
    Off,
}

public enum TellFlash
{
    Outline,
    Full,
    Both,
}

public enum PairSort
{
    Memory,
    Triangles,
    Sound,
    Distance,
    Name,
}

public enum AroundSort
{
    Distance,
    Newest,
    Name,
}

public sealed class Configuration : IPluginConfiguration
{
    public bool Shown = true;
    public bool ToolsFolded;
    public bool PopToolsFolded = true;
    public List<string>? PinnedTools;
    public List<string>? ToolOrder;
    public List<string> HiddenTools = [];

    // Sections of the settings that are folded away, by name.
    public HashSet<string> FoldedSettings = [];
    public Layout Layout = Layout.Blocks;
    public bool RowColours = true;
    public bool BlockColours;
    public string Theme = "Plum";
    public float FontSizePt = 12;
    public bool SmoothFont;

    // On top of the smooth one, which has the letters it lacks.
    public bool ComicSans;
    public float Opacity = 0.82f;
    public float BlockOpacity = 0.8f;
    public bool Locked;
    public bool ClickThrough;
    public bool LocksApart;

    // Locked windows aren't while Ctrl is held.
    public bool CtrlUnlocks = true;

    // Where the bubble was dragged to. Until then it stays at the corner of the chat.
    public System.Numerics.Vector2? BubbleAt;
    public bool Clock24;
    public bool TimeInFront;
    public bool BarInChat = true;
    public bool BarTime = true;
    public ClockKind BarClock;
    public Dictionary<string, bool> BarEntries = [];
    public bool NameColours = true;
    public bool WorldIcon = true;
    public bool FriendIcon = true;
    public bool CompanyIcon = true;

    // The same in lists.
    public bool ListFriend = true;
    public bool ListCompany = true;
    public bool ListSync = true;
    public bool ListFinder = true;

    // Away, in group pose and what keeps tells from arriving.
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<uint> ListIcons =
    [
        Game.Statuses.Busy,
        Game.Statuses.Away,
        Game.Statuses.Posing,
        Game.Statuses.Pvp,
        Game.Statuses.OtherWorld,
        Game.Statuses.Disconnected,
    ];
    public bool SeveralInLists;

    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<uint> ChatStatusIcons = [Game.Statuses.Away];
    public bool SeveralInChat;

    // Mentors, returners and new adventurers.
    public bool NoviceOnly;
    public bool ListingMenu = true;
    public bool MutedLine = true;
    public bool SyncIcon = true;
    public bool JobIcons = true;
    public bool JobIconsAll;
    public bool JobColours;
    public bool HairColours;

    // In percent, how far it is from the window behind it at least. At 0 it is exactly the hair.
    public int HairContrast = 45;
    public bool PluginTags = true;

    // How much of their colour names and plugin alerts keep, in percent.
    public int NameStrength = 100,
        AlertStrength = 100;

    // Babel's, in the chat where it was said.
    public bool Translations = true;
    public List<string> MutedPlugins = [];
    public bool Animate = true;
    public bool HideNames;
    public bool HideTells;
    public bool HoverFocus = true;
    public bool Watchers = true;
    public bool WatchParty = true;
    public bool EyeIcon = true;
    public bool WatchPopup = true;
    public bool ZoneTab = true;
    public bool OnlineTab = true,
        ShowOffline;

    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<string> OnlineOpen = ["friends"];
    public bool PairTab = true;

    // Unless chosen, only for whoever works on Murmur.
    public bool? Profiling;
    public bool PairEffects = true;
    public PairSort PairSort;
    public bool PairIds = true;
    public bool PairShells = true;
    public string PreferSync = "";
    public bool PreferZone;
    public Dictionary<string, string> PausedTwice = [];

    // The sync plugins don't say who someone paused is.
    public Dictionary<string, string> PausedNames = [];
    public bool Broadcasts = true;
    public bool Moodles = true;
    public bool FriendsFirst = true;
    public AroundSort AroundSort;

    // Linkshells and the free company by name on the button beside the text box, and in the "Message…" inside it.
    public bool ShellOnButton = true;
    public bool CompanyOnButton = true;
    public bool ShellInBox;
    public bool CompanyInBox;

    // And wherever else a chat is named, where linkshells always are.
    public bool CompanyOnTab = true;
    public string SideTab = "";
    public List<string> SideOrder = [];

    // The ones that were opened with it.
    public List<string> SideToo = [];
    public float SideWidth = 200;

    // At most. Nothing is as tall as the chat.
    public float SideHeight;

    // Of each one, or of some together, once they were given one of their own.
    public Dictionary<string, SideSize> SideSizes = [];
    public bool ShowWorlds;
    public bool CollapseRepeats = true;

    // In blocks: everything someone says starts below the first word, not below their name.
    public bool LineUp;
    public bool TidyLog = true;
    public bool EmoteBack = true;
    public bool SilentEmotes = true;
    public bool PartyChanges = true;
    public bool FadeWhenIdle;
    public float IdleSeconds = 8;
    public bool Previews = true;
    public float PreviewSeconds = 12;
    public int PreviewMax = 3;
    public bool CallPreviews = true;
    public bool SpeechBubbles = true;
    public bool CalmPreviews;
    public bool CalmTells;
    public bool KeepFocus = true;
    public bool TypingOutline;
    public SendKey OtherSend;

    // Enter goes on where you typed last, also in a popout.
    public bool EnterLast;

    // Which tab Enter opens, by the key held with it. Without an entry, plain Enter opens the chat as it was.
    public Dictionary<string, string> EnterOpens = [];

    // With this before the key, it is what opens when the chosen one can't be.
    public const string Otherwise = "Otherwise";

    // Stands for the window that was typed in last.
    public const string LastWindow = "window";

    // The list that opens by itself. Tab still opens it.
    public bool Suggests = true;
    public bool PanelInput = true;
    public bool SwitchAsTyped = true;
    public bool Spelling = true;
    public bool AutoCorrect;
    public string SpellLanguage = "";
    public List<string> OwnWords = [];
    public bool TakeKeys = true;
    public bool HideNative;
    public bool ShowInGpose;
    public bool HideInCutscenes = true;
    public bool StayWithGameChat;
    public bool HideInFights;

    // After Enter or a message brought it back while hidden. 0 is for as long as that lasts.
    public int StaysOpen = 2;
    public List<string> OpensFor = [];
    public bool HideWithGame = true;
    public bool HighlightMyName = true;
    public List<string> HighlightWords = [];
    public BattleScope Battle = BattleScope.Mine;
    public int DuelStart = 999;
    public string DuelWith = "";
    public bool SaveHistory = true;
    public int HistoryDays = 60;

    // Tells can be kept for longer or shorter than the rest. 0 is forever for both.
    public bool TellsApart;
    public int TellDays;
    public int LoadLines = 1000;
    public bool AskFirst = true;
    public bool AskLinks = true;
    public bool BigEmoji = true;
    public bool OnlineDots = true;
    public List<Mute> Muted = [];
    public Dictionary<string, Habit> EmojiUse = [],
        EmoteUse = [];
    public List<string> EmojiKept = [],
        EmoteKept = [],
        CommandKept = [],
        PhraseKept = [],
        MacroKept = [],
        ActionKept = [],
        SymbolKept = [];

    public bool IsKept(Text.SuggestKind kind, string what) =>
        kind switch
        {
            Text.SuggestKind.Emoji => EmojiKept.Contains(what),
            Text.SuggestKind.Emote => EmoteKept.Contains(what),
            Text.SuggestKind.Phrase => PhraseKept.Contains(what),
            Text.SuggestKind.Command => CommandKept.Contains(what) || ActionKept.Contains(what.TrimStart('/')),
            _ => false,
        };

    public bool NumberParts = true;
    public float HeldPause = 1;
    public RoomLeft RoomLeft = RoomLeft.Number;
    public bool ShowMeant = true;
    public PreviewWhen WritingPreview;

    // Once a cat has walked along the text box. Before that, nothing says that there are cat modes.
    public bool CatsFound;
    public bool CatStays;

    // It comes by once a login until someone clicks it, but not forever.
    public bool CatCaught;
    public int CatWalks;
    public Text.CatMode CatMode;
    public bool RaiseWindows = true;
    public bool SpaceIsText = true;
    public bool TypingSounds = true;
    public bool MenuSounds = true;

    // Picking a suggestion by its number.
    public bool CtrlNumbers;
    public Dictionary<string, Dictionary<string, string>> Drafts = [];
    public List<Reminder> Reminders = [];
    public List<Note> Notes = [];
    public bool Places = true;

    // The chat in a browser.
    public bool Web;
    public bool WebAtHome;
    public bool WebSends = true;
    public int WebPort = 27270;
    public string WebCode = "";

    // Only hashes, with when they were last used.
    public Dictionary<string, DateTime> WebKeys = [];
    public bool DutyMode = true;
    public string DutyView = Convs.Party;
    public bool InDutyLayout;
    public System.Numerics.Vector2 DutyPos,
        DutySize,
        FullPos,
        FullSize;
    public bool RpStyles = true;
    public Dictionary<string, uint> Colours = [];
    public bool UsePeopleColours = true;
    public List<string> PeopleOff = [];
    public Dictionary<string, uint> PeopleColours = [];
    public NameLook EveryName = new();
    public List<AltGroup> Alts = [];
    public bool FollowNames = true;
    public Dictionary<string, string> Renames = [];
    public Dictionary<string, string> Nicknames = [];
    public bool NameWithNickname;
    public bool NicknamesInText;
    public bool ModdedEmotes = true;
    public bool AltNames = true;
    public Dictionary<string, NameLook> PeopleLooks = [];

    // What was picked for them, or as if nothing was.
    public bool Uses(string person) => UsePeopleColours && !PeopleOff.Contains(person);

    public bool PeopleByWorld;
    public Dictionary<string, int> NamePlaces = [];

    // Of who talked near you.
    public Dictionary<string, HairLook> Hair = [];
    public OwnTheme MyTheme = new();
    public List<CustomTab> Tabs = [];
    public List<CustomCommand> Commands = [];
    public List<ActionFolder> ActionFolders = [];
    public List<BarButton> Bar = [];
    public bool HideOthersButtons;
    public bool ActionsAsText;

    // What the plugins in those tabs are called, by their internal name.
    public Dictionary<string, string> PluginNames = [];
    public List<string> HiddenTabs = [];
    public bool Welcome;
    public bool UpdateNotes = true;
    public bool UpdateNotice = true;
    public string HiddenUpdate = "";
    public string LastVersion = "";

    // Languages with thousands of letters that someone has written in.
    public List<string> Letters = [];
    public List<string>? HomeFrom;

    // Only read once, for settings from before HomeFrom.
    public List<string> HomeWithout = [];
    public bool HomeTells;

    // A tell started from a menu is written in Home, if that is what's open.
    public bool TellFromHome;

    // When PlayerTrack was last asked about everyone.
    public DateTime NamesAsked;
    public List<string> QuietShells = [];
    public List<string> Popouts = [];

    // From where to where the chat moved to make room for what is docked to it.
    public System.Numerics.Vector2? PushedFrom,
        PushedTo;

    public int PopoutFade = 10;
    public List<string> TabOrder = [];
    public List<Core.TabFolder> Folders = [];

    // How many tells have a tab, or 0 for all of them.
    public int MostTells;

    // Whether all tells are in a folder, and how it looks.
    public bool TellFolder;
    public Core.TabFolder Tells = new()
    {
        Id = Core.Convs.Tells,
        Name = "Tells",
        Icon = (int)Dalamud.Interface.FontAwesomeIcon.Comments,
    };

    // What the game wouldn't send that fast goes back into the text box.
    public bool TakeBack = true;

    // Popouts to read in only.
    public List<string> NoTextBox = [];
    public Dictionary<string, DateTime> ClosedTells = [];
    public List<Core.Dock> Docks = [];
    public List<SavedLayout> Layouts = [];

    // By character. The ones in the two lists above belong to whoever is logged in.
    public Dictionary<string, OwnTells> TellPopouts = [];

    // What is set for each linkshell. The lists here have the numbers of whoever is logged in.
    public Dictionary<string, OwnShell> Shells = [];
    public Dictionary<string, OwnShell>? ShellsBefore;
    public List<string> ShellCharacters = [];
    public bool KeepPopped;

    // Tells that are popped out are only there, not in Home and the tabs as well.
    public bool PoppedTellsApart;

    // Only those that aren't the same as in the game.
    public Dictionary<Core.Relation, Core.NameStyle> NameStyles = [];
    public bool TellWindow;

    // Every tell in a popout of its own rather than all in one.
    public bool TellsEach;
    public Core.TabStyle TellTabs;
    public bool FlashTells = true;

    // Other chats that flash the way tells do.
    public List<string> FlashFor = [];

    // People who flash in any chat, as Name@World.
    public List<string> Favourites = [];

    // Not during a fight or a cutscene, but afterwards.
    public bool CalmFlash = true;
    public bool MarkUnanswered = true;

    // Tells that need no answer, up to that time.
    public Dictionary<string, DateTime> NoAnswer = [];
    public bool CatchUp = true;
    public TellFlash FlashWindow;
    public bool CountHome = true;
    public bool FlashTaskbar;

    public int Version { get; set; } = 2;

    public bool IsLocked(Dock? popout) => (popout?.Locked ?? Locked) && !(CtrlUnlocks && Dalamud.Bindings.ImGui.ImGui.GetIO().KeyCtrl);

    public void LockAll(bool on)
    {
        Locked = on;
        Docks.ForEach(d => d.Locked = on);
    }

    public void ClickThroughAll(bool on)
    {
        ClickThrough = on;
        Docks.ForEach(d => d.ClickThrough = on);
    }

    // Icons used to be the same in chat and in lists.
    public void SplitIcons()
    {
        if (Version < 2)
            (ListFriend, ListCompany, ListSync, Version) = (FriendIcon, CompanyIcon, SyncIcon, 2);
    }

    // There used to be one lock for every window.
    public void SplitLock()
    {
        if (!LocksApart && Locked)
            LockAll(true);
        LocksApart = true;
    }
}
