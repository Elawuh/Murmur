using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Murmur;

public sealed class Svc
{
    [PluginService]
    public static IDalamudPluginInterface Interface { get; private set; } = null!;

    [PluginService]
    public static IAetheryteList Aetherytes { get; private set; } = null!;

    [PluginService]
    public static IAddonLifecycle Addons { get; private set; } = null!;

    [PluginService]
    public static ISigScanner Scanner { get; private set; } = null!;

    [PluginService]
    public static IPluginLog Log { get; private set; } = null!;

    [PluginService]
    public static IChatGui Chat { get; private set; } = null!;

    [PluginService]
    public static IClientState ClientState { get; private set; } = null!;

    [PluginService]
    public static IPlayerState Player { get; private set; } = null!;

    [PluginService]
    public static ICommandManager Commands { get; private set; } = null!;

    [PluginService]
    public static ICondition Condition { get; private set; } = null!;

    [PluginService]
    public static IDataManager Data { get; private set; } = null!;

    [PluginService]
    public static IFramework Framework { get; private set; } = null!;

    [PluginService]
    public static IGameConfig GameConfig { get; private set; } = null!;

    [PluginService]
    public static IGameGui GameGui { get; private set; } = null!;

    [PluginService]
    public static IGameInteropProvider Hooks { get; private set; } = null!;

    [PluginService]
    public static IKeyState Keys { get; private set; } = null!;

    [PluginService]
    public static IObjectTable Objects { get; private set; } = null!;

    [PluginService]
    public static IPartyList Party { get; private set; } = null!;

    [PluginService]
    public static ISeStringEvaluator Evaluator { get; private set; } = null!;

    [PluginService]
    public static IDtrBar ServerBar { get; private set; } = null!;

    [PluginService]
    public static ITargetManager Targets { get; private set; } = null!;

    [PluginService]
    public static ITextureProvider Textures { get; private set; } = null!;

    [PluginService]
    public static ITextureReadbackProvider Readback { get; private set; } = null!;
}
