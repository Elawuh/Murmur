using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Info = (
    int Version,
    System.Guid Id,
    int Icon,
    string Title,
    string Text,
    string Effect,
    long Length,
    int Type,
    int Stacks,
    int StackSteps,
    uint Modifiers,
    System.Guid Chained,
    int ChainOn,
    string Applier,
    string Dispeller,
    bool Permanent
);

public sealed unsafe partial class WindowTests
{
    // The game's own icons, until the returned action is called.
    private static Action ShowGameIcons()
    {
        var set = typeof(Svc).GetProperties(Any).First(p => p.PropertyType == typeof(ITextureProvider));
        var before = set.GetValue(null);
        var made = new Dictionary<uint, Texture>();
        ISharedImmediateTexture? Icon(uint id)
        {
            if (!made.TryGetValue(id, out var t))
            {
                if (Svc.Data.GameData.GetFile<TexFile>($"ui/icon/{id / 1000 * 1000:D6}/{id:D6}_hr1.tex") is not { } f)
                    return null;
                var px = f.ImageData.ToArray();
                for (var i = 0; i < px.Length; i += 4)
                    (px[i], px[i + 2]) = (px[i + 2], px[i]);
                made[id] = t = Texture.Add(f.Header.Width, f.Header.Height, px);
            }

            return Fake.Of<ISharedImmediateTexture>(("GetWrapOrDefault", _ => (IDalamudTextureWrap)t));
        }

        set.SetValue(
            null,
            Fake.Of<ITextureProvider>(
                ("GetFromGameIcon", _ => Fake.Of<ISharedImmediateTexture>()),
                ("TryGetFromGameIcon", a => (a[1] = Icon(((GameIconLookup)a[0]!).IconId)) is not null)
            )
        );
        return () =>
        {
            set.SetValue(null, before);
            foreach (var t in made.Values)
                t.Dispose();
        };
    }

    private void TestMoodles()
    {
        const string Miri = "Miri Ashdown",
            Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Corin = "Corin Bly",
            Sela = "Sela Marsh";
        var (m, here, config) = (plugin.Moodles, plugin.HomeWorld, plugin.Config);
        var hideIcons = ShowGameIcons();

        Info One(int icon, string title, string text, int stacks = 1) =>
            (1, Guid.NewGuid(), icon, title, text, "", -1, 0, stacks, 1, 0, Guid.Empty, 0, "", "", true);
        var time = DateTime.Now;
        var asked = new List<nint>();
        var on = true;
        var worn = new Dictionary<nint, List<Info>?>
        {
            [1] = [One(210211, "[color=518]Soaked[/color]", "Got caught in the rain. [i]100%[/i] wet.")],
            [2] =
            [
                One(
                    210201,
                    "[glow=17]Walk-up friendly[/glow]",
                    "Come and say hi! I bite only on Tuesdays, and then only people who ask Juno Farrow first."
                ),
                One(210202, "Sleepy", ""),
                One(210203, "Open for RP", "Please send a tell first."),
                One(210204, "Fourth", "x"),
                One(210205, "Fifth", "x"),
                One(210206, "Sixth", "x"),
                One(210207, "Seventh", "x"),
                One(210208, "Eighth", "x"),
                One(210209, "Ninth", "x"),
                One(210210, "Tenth", "x"),
            ],
            [3] = [],
            [4] = null,
            [5] = [One(-4, "bad", ""), One(99999999, "No such icon", "Still readable")],
        };
        (string Name, float Far)[] who = [(Sela, 2), (Hale, 5), (Juno, 9), (Corin, 14), (Miri, 31)];
        m.Clock = () => time;
        m.Running = () => on;
        m.ReadNearby = () => who.Select((p, i) => ((nint)(i + 1), p.Name, here));
        m.Ask = a =>
        {
            asked.Add(a);
            return worn[a];
        };
        plugin.Neighbours.Read = () => who.Select(p => new Neighbours.Person(p.Name, here, p.Far));
        void Later(double s)
        {
            time = time.AddSeconds(s);
            Frames(2);
        }
        for (var until = DateTime.Now.AddSeconds(1.1); DateTime.Now < until; )
            Frames(1);

        plugin.Side.Show("");
        Later(5);
        Ok("moodles: nothing is asked while the list is closed", asked.Count == 0, asked.Count);
        plugin.Side.Show("zone");
        Later(1);
        Frames(3);
        Ok("moodles: everyone is asked once", asked.Order().SequenceEqual([1, 2, 3, 4, 5]), string.Join(",", asked));
        Later(1);
        Ok("moodles: not again right away", asked.Count == 5, asked.Count);
        Later(2.5);
        Ok("moodles: but again after a while", asked.Count == 10, asked.Count);
        Ok(
            "moodles: marks are gone from the text",
            m.Of(Sela, here) is [{ Title: "Soaked", Text: "Got caught in the rain. 100% wet." }],
            m.Of(Sela, here).FirstOrDefault()
        );
        Ok("moodles: none is none", m.Of(Juno, here).Count == 0 && m.Of(Corin, here).Count == 0 && m.Of(Miri, here).Count == 1);
        var edge = plugin.Window.At.X + plugin.Window.Width;
        var line = ImGui.GetTextLineHeight() + 4;
        void Over(int row)
        {
            ImGui.GetIO().AddMousePosEvent(edge + 60, plugin.Window.At.Y + 28 + (row * line) + 8);
            Frames(4);
        }
        Shot("70-moodles");
        Over(1);
        var tip = Paint.Letters();
        Shot("71-moodles-tip");
        Ok(
            "moodles: pointing at someone writes them out",
            tip.Contains("Walk-upfriendly")
                && tip.Contains("Comeandsayhi!")
                && tip.Contains("10Moodles,scrolltoseethemall")
                && !tip.Contains("Tenth"),
            tip
        );
        var (list, still) = (plugin.PersonTip.Moodles, DateTime.UtcNow);
        list.Clock = () => still;
        void Wheel(float turns)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, turns);
            Frames(2);
        }
        Over(0);
        Over(1);
        Wheel(-30);
        Ok("moodles: the wheel passes by at first", !Paint.Letters().Contains("Tenth"), Paint.Letters());
        still = still.AddSeconds(0.1);
        Frames(1);
        still = still.AddSeconds(0.1);
        Frames(1);
        still = still.AddSeconds(0.19);
        Frames(2);
        Wheel(-30);
        Shot("71a-moodles-scrolled");
        var end = Paint.Letters();
        Ok("moodles: then it scrolls to the last one", end.Contains("Tenth") && !end.Contains("Walk-upfriendly"), end);
        Wheel(30);
        Ok("moodles: and back", Paint.Letters().Contains("Walk-upfriendly"), Paint.Letters());
        for (var i = 0; i < 40; i++)
            Say(XivChatType.Say, i % 2 == 0 ? Hale : Sela, $"line {i}");
        plugin.Window.Open(Convs.Near);
        Frames(30);
        var name = Paint.Find("HaleWinterline38") ?? new Vector2(-1);
        void Rests()
        {
            for (var i = 0; i < 4; i++)
            {
                still = still.AddSeconds(0.15);
                Frames(1);
            }
        }
        ImGui.GetIO().AddMousePosEvent(name.X + 6, name.Y + 6);
        Frames(3);
        Rests();
        Shot("71a-moodles-chat");
        Wheel(-30);
        Ok("moodles: scroll from a name in chat too", Paint.Letters().Contains("Tenth"), Paint.Letters());
        Wheel(3);
        Frames(20);
        Ok("moodles: and the chat stays where it is", Paint.Find("HaleWinterline38") == name, (name, Paint.Find("HaleWinterline38")));
        ImGui.GetIO().AddMousePosEvent(name.X + 120, name.Y + 6);
        Frames(3);
        Wheel(3);
        Frames(20);
        Ok("moodles: which scrolls as ever beside the name", Paint.Find("HaleWinterline38") != name);
        plugin.Store.Clear();
        plugin.Window.Open(Convs.Home);
        Frames(3);
        list.Clock = () => DateTime.UtcNow;
        config.SideWidth = 150;
        Frames(3);
        Over(1);
        Frames(3);
        Shot("71b-moodles-beside");
        Over(0);
        Shot("71c-moodles-one");
        config.SideWidth = 200;
        Frames(3);
        Over(0);
        Ok("moodles: a percent sign is only text", Paint.Letters().Contains("100%wet."), Paint.Letters());
        Over(4);
        Ok("moodles: an unknown icon keeps its text", Paint.Letters().Contains("Stillreadable"), Paint.Letters());
        plugin.HideNames(true);
        Frames(3);
        Over(1);
        Ok(
            "moodles: hidden names stay hidden in them",
            !Paint.Letters().Contains("JunoFarrow") && Paint.Letters().Contains("Walk-up"),
            Paint.Letters()
        );
        Shot("72-moodles-hidden");
        plugin.HideNames(false);
        Frames(3);
        plugin.Mutes.Add(Hale, here, DateTime.Now.AddHours(1));
        Over(1);
        Ok("moodles: not from someone muted", !Paint.Letters().Contains("Walk-up"), Paint.Letters());
        plugin.Mutes.Remove(Hale, here);
        config.Theme = "Paper";
        plugin.Save();
        Over(1);
        Shot("73-moodles-paper");
        config.Theme = "Plum";
        plugin.Save();
        ImGui.GetIO().AddMousePosEvent(800, 20);
        Frames(2);
        config.Moodles = false;
        Later(3);
        Ok("moodles: off is off", m.Of(Hale, here).Count == 0);
        config.Moodles = true;
        Later(3);
        on = false;
        Later(1);
        Ok("moodles: gone when that plugin stops", m.Of(Hale, here).Count == 0);
        on = true;
        m.Ask = _ => throw new InvalidOperationException("changed");
        Later(3);
        Ok("moodles: trouble there stays there", m.Of(Hale, here).Count == 0);
        plugin.Side.Show("");
        plugin.Neighbours.Read = () => [];
        m.ReadNearby = () => [];
        Frames(2);
        hideIcons();
    }
}
