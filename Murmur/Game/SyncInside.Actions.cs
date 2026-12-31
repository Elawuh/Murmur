using Murmur.Core;

namespace Murmur.Game;

// The same as the buttons in the sync plugins do, and only when the player clicks.
public sealed unsafe partial class SyncInside
{
    public bool OpenProfile(Finder who) => Try(Lightless, "open a Lightfinder profile", () =>
        {
            var f = Needed(Lightless);
            var player = FinderPlayers(f).First(p => Get(p, "Name") as string == who.Name && Get(p, "World") as string == who.World);
            Call(f.Service(LightFinder + "LightFinderPlayerService"), "OpenProfileAsync", player);
        });

    // Joining is left to the sync plugin's own window.
    public bool OpenShells(string plugin) => Try(plugin, "open its window", () =>
        {
            if (plugin == Lightless)
                Needed(Lightless).Publish("LightlessSync.Services.Mediator.OpenCompactLightfinderPanelMessage");
            else
                Command(plugin);
        });

    public bool OpenWindow(string plugin) => Try(plugin, "open its window", () => Command(plugin));

    public bool Connect(string plugin, bool on) =>
        Try(plugin, on ? "connect it" : "disconnect it", () => Command(plugin, on ? " toggle on" : " toggle off"));

    public bool Pause(SyncPair who, bool pause) => Try(who.Plugin, pause ? "pause someone" : "resume someone", () =>
        {
            var f = Needed(who.Plugin);
            var user = Get(PairOf(f, who), "UserData")!;
            if (who.Plugin == Lightless)
                f.Publish($"LightlessSync.Services.Mediator.{(pause ? "Pause" : "Unpause")}Message", user);
            else if (pause)
                f.Publish("MareSynchronos.Services.Mediator.PauseMessage", user, "Manual", "Indefinitely");
            else
                f.Publish("MareSynchronos.Services.Mediator.UnPauseMessage", user, false);
        });

    // Their own way to load someone anew: paused, and resumed as soon as the server has it.
    public bool Cycle(SyncPair who) => Try(who.Plugin, "cycle someone's pause", () =>
        {
            var f = Needed(who.Plugin);
            f.Publish(Root(who.Plugin) + ".Services.Mediator.CyclePauseMessage", Get(PairOf(f, who), "UserData")!);
        });

    // What "Send Pair Request" in the game's own menu does.
    public bool AskToPair(string plugin, nint player) => Try(plugin, "send a pair request", () =>
        {
            var f = Needed(plugin);
            if (plugin == PlayerSync)
            {
                var ident = Call(f.Service("MareSynchronos.Services.DalamudUtilService"), "GetHashedCIDFromPlayerPointer", player);
                Call(f.Service("MareSynchronos.PlayerData.Pairs.PairInviteManager"), "SendPairRequest", Known(ident));
                return;
            }
            var actors = f.Service("LightlessSync.Services.ActorTracking.ActorObjectService");
            var id = Known(OutOf(actors, "TryGetHashedCidFromAddressSnapshot", player));
            Watch(plugin, "send a pair request", Call(f.Service("LightlessSync.WebAPI.ApiController"), "TryPairWithContentId", id));
            Call(f.Service("LightlessSync.Services.PairRequestService"), "RemoveRequest", id);
        });

    private static string Known(object? id) =>
        id is string { Length: > 0 } known ? known : throw new InvalidOperationException("It does not know them.");

    public bool Reapply(SyncPair who) => Try(who.Plugin, "reapply someone's mods", () =>
        {
            var pair = PairOf(Needed(who.Plugin), who);
            Call(pair, who.Plugin == Lightless ? "ApplyLastReceivedData" : "ReapplyCachedData", true);
        });

    public bool Pause(SyncShell which, bool pause) => Try(which.Plugin, pause ? "pause a syncshell" : "resume a syncshell", () =>
        {
            var f = Needed(which.Plugin);
            var shell = ShellOf(f, which.Plugin, which.Id) ?? throw new InvalidOperationException("You are no longer in it.");
            var (group, own, flag) = (Get(shell, "Group")!, Get(shell, "GroupUserPermissions")!, PausedFlag(shell));
            var now = Convert.ToInt32(own);
            var (root, types, api) = (
                Root(which.Plugin),
                group.GetType().Assembly,
                f.Service(Root(which.Plugin) + ".WebAPI.ApiController")
            );
            var me = Make(types.GetType(root + ".API.Data.UserData", true)!, (string)Get(api, "UID")!);
            var asked = Make(
                types.GetType(root + ".API.Dto.Group.GroupPairUserPermissionDto", true)!,
                group,
                me,
                Enum.ToObject(own.GetType(), pause ? now | flag : now & ~flag)
            );
            Watch(which.Plugin, "pause or resume a syncshell", Call(api, "GroupChangeIndividualPermissionState", asked));
        });

    private static void Watch(string plugin, string what, object? sent) =>
        _ = (sent as Task)?.ContinueWith(
            t => Svc.Log.Warning(t.Exception, "{Plugin} could not {What}.", plugin, what),
            TaskContinuationOptions.OnlyOnFaulted
        );

    public bool Switch(SyncPair who, PairParts part, bool off) => Try(who.Plugin, "switch part of a sync", () =>
        {
            var f = Needed(who.Plugin);
            var pair = PairOf(f, who);
            var (user, own) = (Get(pair, "UserData")!, Get(pair, "UserPair.OwnPermissions")!);
            var (now, flag) = (Convert.ToInt32(own), Flag(own, part));
            var made = Enum.ToObject(own.GetType(), off ? now | flag : now & ~flag);
            var root = Root(who.Plugin);
            var type = own.GetType().Assembly.GetType(root + ".API.Dto.User.UserPermissionsDto", true)!;
            var sent = Call(
                f.Service(root + ".WebAPI.ApiController"),
                "UserSetPairPermissions",
                Activator.CreateInstance(type, user, made)!
            );
            Watch(who.Plugin, "switch part of a sync", sent);
        });

    public bool OpenProfile(SyncPair who) => Try(who.Plugin, "open a profile", () =>
        {
            var f = Needed(who.Plugin);
            var pair = PairOf(f, who);
            if (who.Plugin == Lightless)
                f.Publish("LightlessSync.Services.Mediator.ProfileOpenRequestedMessage", pair, "Preferred");
            else
                f.Publish("MareSynchronos.Services.Mediator.ProfileOpenStandaloneMessage", pair);
        });

    // PlayerSync only has /psync when another plugin already took /sync.
    private static void Command(string plugin, string with = "")
    {
        if (!(plugin == Lightless ? ["/light"] : new[] { "/psync", "/sync" }).Any(c => Svc.Commands.ProcessCommand(c + with)))
            throw new InvalidOperationException("It has no such command.");
    }

    private static object PairOf(Found f, SyncPair who) =>
        Call(f.Service(Root(who.Plugin) + ".PlayerData.Pairs.PairManager"), "GetPairByUID", who.Uid)
        ?? throw new InvalidOperationException("They are no longer paired.");
}
