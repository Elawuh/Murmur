using System.Text.Json;
using System.Text.RegularExpressions;

namespace Murmur.Web;

// The emoji, icons and letters of the page: the same ones as in the game window. Any thread.
public sealed partial class Pictures(string emoji, string assets)
{
    private readonly GameIcons icons = new();

    [GeneratedRegex(@"^[0-9a-f]{2,6}(-[0-9a-f]{2,6}){0,11}\z")]
    private static partial Regex EmojiFile();

    public WebServer.Reply Emoji(string file) => EmojiFile().IsMatch(file) ? From(Path.Combine(emoji, file + ".png"), "image/png") : None;

    public WebServer.Reply Icon(string id) =>
        uint.TryParse(id, out var n) && icons.Of(n) is { } png ? new WebServer.Reply(200, "image/png", png) { Keep = true } : None;

    public WebServer.Reply Status(string id) =>
        uint.TryParse(id, out var n) && icons.OfStatus(n) is { } png ? new WebServer.Reply(200, "image/png", png) { Keep = true } : None;

    // Plugins ship all kinds of files as their icon. Only what is really a PNG goes out.
    public static WebServer.Reply Plugin(string file)
    {
        if (file.Length == 0 || !File.Exists(file))
            return None;
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var start = new byte[4];
        return s.ReadAtLeast(start, 4, false) == 4 && start.AsSpan().SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47])
            ? From(file, "image/png")
            : None;
    }

    public WebServer.Reply IconFont() => Font("FontAwesome*Solid*.otf");

    public WebServer.Reply TextFont() => Font("NotoSansCJKjp-Medium.otf");

    private WebServer.Reply Font(string name) =>
        Directory.Exists(assets) && Directory.GetFiles(assets, name).Order().FirstOrDefault() is { } file ? From(file, "font/otf") : None;

    private static WebServer.Reply From(string file, string type) =>
        File.Exists(file) ? new WebServer.Reply(200, type, []) { File = file, Keep = true } : None;

    private static WebServer.Reply None => WebServer.Json("""{"error":"Not here"}""", 404);

    private static readonly Lazy<WebServer.Reply> all = new(() =>
        WebServer.Json(
            JsonSerializer.Serialize(
                Core.Emoji.All.Select(e => new
                {
                    n = e.Name,
                    f = e.File,
                    g = e.Category,
                    w = e.Words,
                })
            )
        ) with
        {
            Keep = true,
        }
    );

    public static WebServer.Reply AllEmoji => all.Value;
}
