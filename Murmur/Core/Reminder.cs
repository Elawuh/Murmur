namespace Murmur.Core;

[Serializable]
public sealed class Reminder
{
    public string Character = "",
        Conv = "";

    // Without one it is once the duty is over.
    public DateTime? At;

    public bool IsDue(DateTime now, bool inDuty) => At is { } at ? now >= at : !inDuty;
}
