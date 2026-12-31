using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace Murmur.Game;

// What the game itself keeps of the chat, for what was said while Murmur wasn't there to hear it.
public static unsafe class GameLog
{
    public readonly record struct Line(
        XivChatType Type,
        SeString Sender,
        SeString Text,
        XivChatRelationKind Source,
        XivChatRelationKind Target,
        int Time
    );

    private const int Most = 2000;

    // How many lines there have been. The next one gets this number.
    public static Func<int> Count = () =>
    {
        var log = RaptureLogModule.Instance();
        return log == null ? 0 : log->LogMessageCount;
    };

    // By the server's clock, as the times in the log are.
    public static Func<int> Now = () => (int)Framework.GetServerTime();

    // Everything from that number on, oldest first.
    public static Func<int, List<Line>> From = Read;

    private static List<Line> Read(int first)
    {
        var found = new List<Line>();
        var log = RaptureLogModule.Instance();
        if (log == null)
            return found;
        using var sender = new Utf8String();
        using var text = new Utf8String();
        for (var i = Math.Max(first, log->LogMessageCount - Most); i < log->LogMessageCount; i++)
        {
            LogInfo info;
            int time;
            if (!log->GetLogMessageDetail(i, &info, &sender, &text, &time))
                continue;
            found.Add(
                new Line(
                    (XivChatType)info.LogKind,
                    SeString.Parse(sender.AsSpan()),
                    SeString.Parse(text.AsSpan()),
                    (XivChatRelationKind)info.SourceKind,
                    (XivChatRelationKind)info.TargetKind,
                    time
                )
            );
        }

        return found;
    }
}
