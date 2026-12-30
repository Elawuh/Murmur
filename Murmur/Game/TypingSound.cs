using FFXIVClientStructs.FFXIV.Client.UI;

namespace Murmur.Game;

// The sounds of the game's own chat box.
public sealed class TypingSound
{
    public const uint Opens = 35,
        Closes = 3;

    // Between two messages the text box lets go for a moment.
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.25);

    public Action<uint> Play = PlayInGame;

    private bool typing;
    private DateTime last;

    public void Update(bool now, bool wanted, DateTime time)
    {
        if (now)
            last = time;
        if (now == typing || (!now && time - last < Pause))
            return;
        typing = now;
        if (wanted)
            Play(typing ? Opens : Closes);
    }

    private static unsafe void PlayInGame(uint sound) => UIGlobals.PlaySoundEffect(sound);
}
