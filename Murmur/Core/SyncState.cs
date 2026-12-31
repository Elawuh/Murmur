using System.Text.RegularExpressions;

namespace Murmur.Core;

public static partial class SyncState
{
    private static readonly TimeSpan Late = TimeSpan.FromMinutes(2);

    // PlayerSync says this in chat, for those who let it. The token itself is never looked at.
    [GeneratedRegex(@"\bPlayerSync token will refresh in about (\d{1,2}) minutes?")]
    private static partial Regex Soon();

    public static TimeSpan? Refresh(string text) =>
        Soon().Match(text) is { Success: true } m ? TimeSpan.FromMinutes(int.Parse(m.Groups[1].ValueSpan)) : null;

    public static bool Over(DateTime refresh, DateTime now) => now - refresh > Late;

    public static bool Busy(string state) =>
        state is "Connecting" or "Reconnecting" or "Disconnecting" or "Discovering" or "WaitingForDatabase" or "WaitingForCache";

    // Nothing to say while it is connected and nothing is about to happen.
    public static string Note(string plugin, string state, DateTime? refresh, DateTime now) =>
        state switch
        {
            "" or "Connected" => refresh is not { } at || Over(at, now) ? ""
            : at - now < TimeSpan.FromMinutes(1) ? $"{plugin} refreshes any moment"
            : $"{plugin} refreshes in {Math.Ceiling((at - now).TotalMinutes):0} min",
            _ when Busy(state) => $"{plugin} is reconnecting…",
            "Unauthorized" or "Forbidden" or "NoSecretKey" => $"{plugin} needs a new login",
            _ when state.StartsWith("OAuth", StringComparison.Ordinal) => $"{plugin} needs a new login",
            _ => $"{plugin} is not connected",
        };
}
