using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // One picture for each look in docs/overview.png.
    private void TakeReadme()
    {
        var (config, here) = (plugin.Config, plugin.HomeWorld);
        plugin.Neighbours.Read = () =>
            [
                new Neighbours.Person("Hale Winter", here, 2.4f),
                new Neighbours.Person("Juno Farrow", here, 5.1f),
                new Neighbours.Person("Sela Marsh", here, 8.7f),
                new Neighbours.Person("Corin Bly", here, 12.3f),
                new Neighbours.Person("Miri Ashdown", here, 19.6f),
            ];
        config.PairIds = false;
        var name = Names.LinkshellName;
        Arrange();
        Names.LinkshellName = c =>
            c == "ls1" ? "Lantern Market"
            : c == "cw1" ? "Moonlit Teahouse"
            : name(c);
        config.Colours["cw1"] = Colour(0xc79bff);
        config.Colours["ls1"] = Colour(0xff9ccf);
        Say(XivChatType.Ls1, "Hale Winter", "new glams tonight");
        ListTells(TabStyle.Side);
        Teahouse("we leave from the docks!");
        plugin.Restyle();
        Look();
        HoverMessage("givemefive");
        Shot("look-1", Night(0x140d33, 0x8a4bc4, 0xff9ed6, 0x150b2b));

        // Own colours, names that glow, a folder for the linkshells.
        plugin.Window.TogglePop("cw1");
        config.MyTheme = new()
        {
            Bg = Colour(0x10262b),
            Side = Colour(0x0a1a1e),
            Raise = Colour(0x1f434a),
            Ink = Colour(0xeaf8f8),
            Dim = Colour(0x9cc0c3),
            Accent = Colour(0xb79bff),
        };
        (config.Theme, config.BlockColours) = (Theme.OwnName, true);
        config.PeopleLooks[$"Juno Farrow@{here}"] = new NameLook { Gradient = true, To = Colour(0xff5fa2) };
        config.PeopleLooks[$"Miri Ashdown@{here}"] = new NameLook { Glow = true, GlowColour = Colour(0xb04cff) };
        config.PeopleLooks[$"Corin Bly@{here}"] = new NameLook { Gradient = true, To = Colour(0x5fd8ff) };
        plugin.Window.NewFolder("Linkshells", "cw1");
        TabFolders.Put(config.Folders, config.Folders[0], "ls1");
        ListTells(TabStyle.Icons);
        plugin.Side.Show(SidePanel.Zone);
        SilentEmote("Hale Winter", "/wave");
        Look();
        ImGui.GetIO().AddMousePosEvent(530, 311);
        Frames(30);
        Shot("look-2", Night(0x061a2e, 0x1f8f96, 0xb79bff, 0x05141f));

        // Before a fight: the macro over the game, and what was said while away.
        config.BlockColours = false;
        (config.Theme, config.Layout) = ("Smoke", Murmur.Layout.Rows);
        ListTells(TabStyle.Row);
        foreach (var conv in new[] { Convs.Company, Convs.Party })
            plugin.Window.TogglePop(conv);
        Pin(
            "Lantern Trial",
            "Towers　　North　　South",
            "First　　　MT　H1　　OT　H2",
            "Second　　D1　D3　　D2　D4",
            "Stack in the middle, then spread",
            "Swap tanks after the third hit",
            "Limit break on the last lantern"
        );
        BackFromAway();
        Look();
        Highlight();
        Shot("look-3", Night(0x090b22, 0x3b3f9a, 0xa9b4ff, 0x080a1c));

        // Weeks of chat, to look through by day.
        plugin.CatchUp.Dismiss();
        config.TellWindow = false;
        config.Popouts.Clear();
        config.Folders.Clear();
        plugin.SyncPopouts();
        (config.Theme, config.Layout) = ("Paper", Murmur.Layout.Blocks);
        config.Colours["cw1"] = Colour(0x7a3fc4);
        config.Colours["ls1"] = Colour(0xb8327c);
        Remember();
        foreach (var tell in plugin.Store.Tells.ToList())
            plugin.Store.MarkRead(tell);
        ClickOn(300, 40);
        plugin.Side.Show("");
        plugin.Logs.OpenLogs();
        Frames(4);
        ImGui.SetWindowPos("Chat logs###MurmurLogs", new Vector2(488, 130));
        ImGui.SetWindowSize("Chat logs###MurmurLogs", new Vector2(602, 552));
        typeof(LogWindow).GetMethod("Pick", Any)!.Invoke(plugin.Logs, [Period.Day(DateTime.Today.AddDays(-3)), 0.0]);
        for (var i = 0; i < 200 && (i < 10 || plugin.Logs.Reading); i++)
        {
            Frames(1);
            Thread.Sleep(5);
        }
        Look();
        Shot("look-4", Night(0xb9a8ee, 0xffd9ec, 0xffffff, 0x9a86cf));

        void ListTells(TabStyle style) => config.TellTabs = config.Docks.Single(d => d.Tells).Root.Style = style;

        void Pin(params string[] lines)
        {
            foreach (var line in lines)
                Say(XivChatType.Echo, "", line);
            Frames(3);
            var said = plugin.Store.Get(Convs.Alerts).TakeLast(lines.Length).ToList();
            typeof(ChatWindow).GetMethod("Pin", Any, [typeof(List<Murmur.Store.ChatMessage>)])!.Invoke(plugin.Window, [said]);
            Frames(6);
            // Without the note about it.
            var stream = typeof(ChatWindow).GetField("stream", Any)!.GetValue(plugin.Window)!;
            typeof(StreamView).GetField("saidUntil", Any)!.SetValue(stream, default(DateTime));
            Frames(20);
            var window = "x###MurmurPop" + config.Docks.Single(d => d.Find(Convs.Pinned) is not null).Id;
            ImGui.SetWindowPos(window, new Vector2(708, 290));
            ImGui.SetWindowSize(window, new Vector2(382, 220));
        }

        void Remember()
        {
            var today = DateTime.Today;
            (string Who, XivChatType Type, string Conv, string Text)[] said =
            [
                ("Juno Farrow", XivChatType.Say, Convs.Near, "is it snowing or is that your glam?"),
                ("Miri Ashdown", XivChatType.Say, Convs.Near, "both, I hope"),
                ("Sela Marsh", XivChatType.FreeCompany, Convs.Company, "the garden is ready, bring seeds!"),
                ("Hale Winter", XivChatType.FreeCompany, Convs.Company, "I only have onions"),
                ("Sela Marsh", XivChatType.FreeCompany, Convs.Company, "then we grow onions"),
                ("Corin Bly", XivChatType.Party, Convs.Party, "one more try?"),
                ("Hale Winter", XivChatType.Party, Convs.Party, "you said that five tries ago"),
                ("Corin Bly", XivChatType.Party, Convs.Party, "and I was right every time"),
                ("Miri Ashdown", XivChatType.Say, Convs.Near, "the cat has your chair again"),
                ("Juno Farrow", XivChatType.Say, Convs.Near, "it's the cat's chair now"),
            ];
            foreach (var back in new[] { 1, 2, 3, 5, 6, 8, 9, 10, 13, 15, 16, 17, 20, 22, 23, 27 })
                plugin.History.Import(
                    plugin.Character,
                    said.Select(
                            (m, i) =>
                                new Murmur.Store.ChatMessage
                                {
                                    Time = today.AddDays(-back).AddHours(20).AddMinutes(i * 7),
                                    Type = m.Type,
                                    Conv = m.Conv,
                                    Name = m.Who,
                                    World = here,
                                    Body = System.Text.Encoding.UTF8.GetBytes(m.Text),
                                    Text = m.Text,
                                }
                        )
                        .ToList()
                );
        }

        static uint Colour(uint rgb) => 0xff000000 | ((rgb & 0xff) << 16) | (rgb & 0xff00) | (rgb >> 16);

        // Minimised, with what was just said in it.
        void Teahouse(string text)
        {
            plugin.Window.TogglePop("cw1");
            Frames(4);
            var pane = windows.Windows.OfType<PanelWindow>().Single(p => p.Dock.Find("cw1") is not null);
            pane.Dock.BubbleAt = new Vector2(30, 160);
            pane.Minimise();
            Frames(4);
            // A popout counts as open for a moment longer.
            Thread.Sleep(600);
            Frames(4);
            var clock = DateTime.Now;
            plugin.Previews.Now = () => clock;
            Say(XivChatType.CrossLinkShell1, "Juno Farrow", text);
            for (var i = 0; i < 6; i++)
            {
                clock = clock.AddSeconds(0.3);
                Frames(1);
            }
        }

        void BackFromAway()
        {
            var now = DateTime.Now;
            plugin.CatchUp.Clear();
            Missed("Sela Marsh", Convs.Tell("Sela Marsh", here), "are you around later?");
            Missed("Sela Marsh", Convs.Tell("Sela Marsh", here), "I found the glam you wanted!");
            Missed("Miri Ashdown", Convs.Tell("Miri Ashdown", here), "got a minute?");
            Missed("Hale Winter", Convs.Company, "maps in ten minutes, who's coming?");
            void Missed(string name, string conv, string text) =>
                plugin.CatchUp.Add(
                    new Murmur.Store.ChatMessage
                    {
                        Time = now,
                        Type = conv == Convs.Company ? XivChatType.FreeCompany : XivChatType.TellIncoming,
                        Conv = conv,
                        Name = name,
                        World = here,
                        Body = System.Text.Encoding.UTF8.GetBytes(text),
                        Text = text,
                    },
                    now
                );
            plugin.CatchUp.Update(true, () => now.AddMinutes(-1));
            plugin.CatchUp.Update(false, () => now);
        }

        void SilentEmote(string name, string command)
        {
            var now = DateTime.Now;
            plugin.EmoteBack.Now = () => now;
            plugin.EmoteBack.AtMe(new(name), here, plugin.Actions.Emotes().First(e => e.Command == command).Id);
            now = now.AddSeconds(2);
            Frames(3);
        }

        void Look()
        {
            ImGui.GetIO().AddMousePosEvent(620, 100);
            plugin.Restyle();
            plugin.Save();
            Frames(60);
        }

        void Highlight()
        {
            // What Juno said about the cat.
            var io = ImGui.GetIO();
            var (from, to) = (Paint.Find("itbitme") ?? default, Paint.Find("yesterday", true) ?? default);
            io.AddMousePosEvent(from.X + 1, from.Y + 10);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(1);
            io.AddMousePosEvent(to.X + 6, to.Y + 10);
            Frames(3);
            io.AddMouseButtonEvent(0, false);
            Frames(2);
            io.AddMousePosEvent(620, 100);
            Frames(20);
        }

        void HoverMessage(string words)
        {
            if (Paint.Find(words) is { } at)
                ImGui.GetIO().AddMousePosEvent(at.X + 20, at.Y + 8);
            Frames(8);
        }
    }

    // Stars over three rows of hills, with the last light behind them.
    private static Func<float, float, Vector3> Night(uint top, uint low, uint light, uint near)
    {
        var (above, below, glow, front) = (Rgb(top), Rgb(low), Rgb(light), Rgb(near));
        var random = new Random(7);
        var stars = Enumerable
            .Range(0, 190)
            .Select(i =>
                (At: new Vector2(random.NextSingle() * W, random.NextSingle() * H * 0.72f), Size: 0.5f + (random.NextSingle() * 0.9f))
            )
            .ToArray();
        // The one the others gather around.
        var big = new Vector2(W * 0.55f, H * 0.17f);
        return (x, y) =>
        {
            var at = new Vector2(x, y);
            var colour = Vector3.Lerp(above, below, MathF.Pow(Math.Clamp(y / (H * 0.8f), 0, 1), 1.4f));
            var horizon = (y - (H * 0.62f)) / (H * 0.2f);
            colour = Vector3.Lerp(
                colour,
                glow,
                0.6f * MathF.Exp(-horizon * horizon) * (0.65f + (0.35f * MathF.Cos((x - (W * 0.55f)) / 330f)))
            );
            foreach (var s in stars)
            {
                var d = Vector2.DistanceSquared(at, s.At);
                if (d < 16)
                    colour = Vector3.Lerp(colour, Vector3.One, 0.85f * MathF.Exp(-d / (s.Size * s.Size)));
            }

            var (dx, dy) = (MathF.Abs(x - big.X), MathF.Abs(y - big.Y));
            var ray = MathF.Exp(-dx / 26 - (dy * dy / 2.2f)) + MathF.Exp(-dy / 38 - (dx * dx / 2.2f));
            var far = Vector2.Distance(at, big);
            colour = Vector3.Lerp(colour, glow, 0.5f * MathF.Exp(-far / 46));
            colour = Vector3.Lerp(colour, Vector3.One, Math.Clamp(ray + MathF.Exp(-far * far / 14), 0, 1));
            for (var row = 0; row < 3; row++)
            {
                var edge =
                    (H * (0.62f + (0.12f * row)))
                    + (30 * MathF.Sin((x / (150f - (20 * row))) + (row * 2.1f)))
                    + (12 * MathF.Sin((x / 57f) + (row * 1.3f)));
                colour = Vector3.Lerp(colour, Vector3.Lerp(below, front, 0.5f + (0.24f * row)), Math.Clamp(y - edge, 0, 1));
            }

            return colour;
        };

        static Vector3 Rgb(uint c) => new Vector3((c >> 16) & 0xff, (c >> 8) & 0xff, c & 0xff) / 255;
    }
}
