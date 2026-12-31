namespace Murmur.Core;

[Serializable]
public sealed class SideSize
{
    public float Wide;

    // At most, or 0 for as tall as the chat.
    public float Tall;
    public float Share = 0.5f;
}
