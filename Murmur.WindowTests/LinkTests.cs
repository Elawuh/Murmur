using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Lumina.Text.Payloads;
using Murmur;
using Murmur.Core;
using Murmur.UI;
using Newtonsoft.Json;
using SeStringBuilder = Lumina.Text.SeStringBuilder;

public sealed unsafe partial class WindowTests
{
    // The links the game puts into its own messages, besides items, maps, quests and listings.
    private void TestPageLinks()
    {
        var (w, open) = (plugin.Window, StreamView.OpenPage);
        var opened = new List<(LinkMacroPayloadType, uint)>();
        StreamView.OpenPage = (kind, id) => opened.Add((kind, id));
        plugin.Store.Clear();
        w.Open(Convs.Home);
        void Link(LinkMacroPayloadType kind, uint id, string word)
        {
            var text = new SeStringBuilder().Append("look ").PushLink(kind, id, 0, 0).Append(word).PopLink().ToArray();
            Say(XivChatType.Say, "Hale Winter", SeString.Parse(text));
        }
        Link(LinkMacroPayloadType.Achievement, 1234, "Moonwalker");
        Link(LinkMacroPayloadType.HowTo, 21, "Swimming");
        Link(LinkMacroPayloadType.PartyFinderNotification, 0, "Finder");
        Link(LinkMacroPayloadType.Status, 48, "Snack");
        Frames(5);
        void Click(string word, int button = 0)
        {
            var at = Paint.Find(word) ?? new Vector2(-1);
            ClickOn(at.X + 8, at.Y + 6, button);
            Frames(2);
        }
        foreach (var word in new[] { "Moonwalker", "Swimming", "Finder", "Snack" })
            Click(word);
        Ok(
            "links: achievements, help and the party finder open",
            opened
                is [

                    (LinkMacroPayloadType.Achievement, 1234),

                    (LinkMacroPayloadType.HowTo, 21),

                    (LinkMacroPayloadType.PartyFinderNotification, 0),
                ],
            string.Join(", ", opened)
        );
        Frames(3);
        Ok("links: a status says what it does", Paint.Letters().Contains("WellFed"));
        Shot("108-status-link");
        StreamView.OpenPage = open;
        plugin.Store.Clear();
        ClickOn(W - 3, 3);
        Frames(3);
    }

    private void TestDamagedSettings()
    {
        var told = 0;
        SettingsFile File(Func<Configuration?> read) => new(read, _ => { }, () => null, _ => told++);
        Configuration? Half() => JsonConvert.DeserializeObject<Configuration>("{ \"Theme\": \"Pap");
        Configuration? Wrapped()
        {
            try
            {
                return Half();
            }
            catch (Exception e)
            {
                throw new System.Reflection.TargetInvocationException(e);
            }
        }
        Ok("settings: half a file starts over", File(Half).Load().Welcome && File(Wrapped).Load().Welcome && told == 2, told);
        var locked = false;
        try
        {
            File(() => throw new IOException("in use")).Load();
        }
        catch (IOException)
        {
            locked = true;
        }
        Ok("settings: but one that is only in use is never replaced", locked && told == 2);
    }
}
