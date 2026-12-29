using System.Reflection;
using Dalamud.Game.Text;
using Lumina.Text;
using Murmur.Core;
using Murmur.Store;
using Murmur.Text;
using Newtonsoft.Json.Linq;

namespace Murmur.Game;

// What changed in this version, as the plugin installer has it too.
public sealed record WhatsNew(string Version, string[] Changes)
{
    public static WhatsNew Read()
    {
        using var file = Assembly.GetExecutingAssembly().GetManifestResourceStream("Murmur.repo.json")!;
        using var text = new StreamReader(file);
        var entry = JArray.Parse(text.ReadToEnd())[0];
        var version = System.Version.Parse((string)entry["AssemblyVersion"]!);
        return new WhatsNew(version.ToString(3), ((string)entry["Changelog"]!).Split('\n'));
    }

    public ChatMessage Message()
    {
        var sb = new SeStringBuilder().Append($"[Murmur] Updated to {Version}");
        foreach (var line in Changes)
            sb.AppendNewLine().Append(line.StartsWith("- ") ? "• " + line[2..] : line);
        var body = sb.ToArray();
        return new ChatMessage
        {
            Time = DateTime.Now,
            Type = XivChatType.Echo,
            Conv = Convs.Alerts,
            Body = body,
            Text = MessageText.Plain(body),
        };
    }
}
