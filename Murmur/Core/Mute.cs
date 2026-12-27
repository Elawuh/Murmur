namespace Murmur.Core;

[Serializable]
public sealed class Mute
{
    public string Name = "",
        World = "";
    public DateTime? Until;
    public string Session = "";
}
