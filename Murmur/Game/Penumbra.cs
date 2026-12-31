using System.Collections.Concurrent;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using Lumina.Excel.Sheets;
using Murmur.Core;

namespace Murmur.Game;

public static unsafe class Penumbra
{
    public const string Name = "Penumbra";

    private static bool warned;
    private static ((int Race, int Face) Who, List<ModdedEmotes.Play> Plays) kept = ((0, 0), []);

    // What sounds and effects are in a file, and when that file was written.
    private static readonly ConcurrentDictionary<string, (DateTime Written, string[] Starts)> known = new();

    // What your character would play as it looks now. Null without Penumbra, or while it isn't there.
    public static Func<Dictionary<uint, ModdedEmotes.Emote>>? Emotes()
    {
        if (!OtherPlugins.IsOn(Name))
            return null;
        try
        {
            if (Looks() is not { } who || !Ask<bool>("GetEnabledState").InvokeFunc())
                return null;
            var mods = Ask<string>("GetModDirectory").InvokeFunc();
            var names = new Dictionary<string, string>(
                Ask<Dictionary<string, string>>("GetModList").InvokeFunc(),
                StringComparer.OrdinalIgnoreCase
            );
            return () => Read(who, mods, names);
        }
        catch (Exception e)
        {
            Warn(e);
            return null;
        }
    }

    // Not on the game's thread: it reads many files the first time.
    private static Dictionary<uint, ModdedEmotes.Emote> Read((int Race, int Face) who, string mods, Dictionary<string, string> names)
    {
        try
        {
            if (kept.Who != who)
                kept = (who, PlaysOf(who.Race, who.Face));
            var ask = Svc.Interface.GetIpcSubscriber<string[], string[], Task<(string[], string[][])>>("Penumbra.ResolvePlayerPathsAsync");
            return ModdedEmotes.Sort(
                kept.Plays,
                files => ask.InvokeFunc([.. files], []).GetAwaiter().GetResult().Item1,
                Starts,
                Svc.Data.FileExists,
                mods,
                names
            );
        }
        catch (Exception e)
        {
            Warn(e);
            return [];
        }
    }

    private static void Warn(Exception e)
    {
        if (!warned)
            Svc.Log.Warning(e, "Could not ask Penumbra about emotes, so modded ones aren't marked");
        warned = true;
    }

    // Of a file of the game, or of one of a mod.
    private static string[] Starts(string file)
    {
        try
        {
            var own = Path.IsPathRooted(file);
            var written = own ? File.GetLastWriteTimeUtc(file) : default;
            if (known.TryGetValue(file, out var before) && before.Written == written)
                return before.Starts;
            var starts = (own ? File.ReadAllBytes(file) : Svc.Data.GetFile(file)?.Data) is { } data ? EmoteFiles.Starts(data) : [];
            known[file] = (written, starts);
            return starts;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // As drawn, so with whatever another plugin changed.
    private static (int Race, int Face)? Looks()
    {
        if (Svc.Objects.LocalPlayer is not { } me)
            return null;
        var body = (CharacterBase*)((GameObject*)me.Address)->DrawObject;
        if (
            body == null
            || body->GetObjectType() != FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType.CharacterBase
            || body->GetModelType() != CharacterBase.ModelType.Human
        )
            return null;
        return (((Human*)body)->RaceSexId, ((Human*)body)->FaceId);
    }

    private static List<ModdedEmotes.Play> PlaysOf(int race, int face)
    {
        var plays = new List<ModdedEmotes.Play>();
        foreach (var e in Svc.Data.GetExcelSheet<Emote>())
            if (e.Icon != 0)
                plays.AddRange(
                    EmoteFiles.PlaysOf(
                        e.RowId,
                        [.. e.ActionTimeline.Select(t => t.RowId == 0 ? "" : t.ValueNullable?.Key.ExtractText() ?? "")],
                        race,
                        face,
                        Svc.Data.FileExists
                    )
                );
        return plays;
    }

    public static Func<ModdedEmotes.Mod, bool> Show = Open;

    // Its window, at this mod. False when it couldn't.
    private static bool Open(ModdedEmotes.Mod mod)
    {
        const int mods = 1;
        try
        {
            return Svc.Interface.GetIpcSubscriber<int, string, string, int>("Penumbra.OpenMainWindow.V5").InvokeFunc(mods, mod.Folder, "")
                == 0;
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "Could not open Penumbra");
            return false;
        }
    }

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T> Ask<T>(string what) => Svc.Interface.GetIpcSubscriber<T>("Penumbra." + what);
}
