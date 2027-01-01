using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Lumina.Excel.Sheets;
using Murmur;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestFeatures(string here)
    {
        Ok(
            "a name is only found whole",
            Found("Ann Lee", "Ann Lee")
                && Found("\u0002Ann Lee\u0003World", "Ann Lee")
                && !Found("Joann Lee", "ann Lee")
                && !Found("Ann Leeds", "Ann Lee")
                && !Found("", "Ann Lee")
                && Found("Ann Leeds Ann Lee", "Ann Lee")
        );
        static bool Found(string sender, string name) =>
            Murmur.Game.GameActions.HasName(System.Text.Encoding.UTF8.GetBytes(sender), System.Text.Encoding.UTF8.GetBytes(name));
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Miri = "Miri Ashdown";
        var w = plugin.Window;
        var input = w.Input;

        w.Open(Convs.Company);
        w.Focus(null, "");
        Frames(3);
        Clear();
        Type("half a thought");
        w.Open(Convs.Party);
        Frames(4);
        Ok("another tab starts empty", Text() == "", Text());
        w.Focus(null, "");
        Frames(3);
        Type("party plan");
        Frames(2);
        Ok("the tab left shows a mark", input.HasDraft(Convs.Company) && !input.HasDraft(Convs.Alerts));
        Shot("20-drafts");
        w.Open(Convs.Company);
        Frames(4);
        Ok("coming back brings the draft back", Text() == "half a thought" && input.Target.Conv == Convs.Company, Text());
        w.Open(Convs.Alerts);
        Frames(4);
        w.Open(Convs.Party);
        Frames(4);
        Ok("a tab without a channel doesn't mix them up", Text() == "party plan", Text());
        w.Open(Convs.Home);
        Frames(3);
        var kept = input.Export();
        Ok(
            "both are kept for the next start",
            kept.ContainsValue("half a thought") && kept.ContainsValue("party plan"),
            string.Join("|", kept)
        );
        plugin.Config.SaveHistory = true;
        Frames(2);
        input.Reset();
        input.Import(kept);
        Frames(2);
        w.Open(Convs.Company);
        Frames(3);
        Ok("and are back after it", Text() == "half a thought", Text());
        Clear();
        w.Open(Convs.Party);
        Frames(3);
        Clear();
        Ok("nothing is left behind once cleared", !input.HasDraft(Convs.Company) && !input.HasDraft(Convs.Party));

        w.Open(Convs.Near);
        Frames(3);
        Say(XivChatType.Say, Hale, "Hale leans in. \"You came back,\" she says. *smiles* ((phone, brb))");
        Say(XivChatType.Say, "Wren Halloway", "\"I said I would.\" *sits down* ((np))");
        Say(XivChatType.Say, Juno, "open house at Mist W12 P30, all welcome!");
        Say(XivChatType.Say, Hale, "hunt is up in Middle La Noscea (12.3, 8.1)");
        Frames(4);
        ImGui.GetIO().AddMousePosEvent(700, 60);
        Shot("21-rp-and-places");
        Murmur.Game.Travel.Here = () => here;
        Murmur.Game.Travel.HasLifestream = () => true;
        Murmur.Game.Travel.Busy = () => false;
        var went = new List<Place>();
        Murmur.Game.Travel.Go = p =>
        {
            went.Add(p);
            return true;
        };
        var placeField = typeof(Murmur.UI.ChatWindow).GetField("place", Any)!;
        for (var y = w.At.Y + 230; y > w.At.Y + 40 && placeField.GetValue(w) is null; y -= 8)
        for (var x = w.At.X + 260; x < w.At.X + 300 && placeField.GetValue(w) is null; x += 40)
        {
            ImGui.GetIO().AddMousePosEvent(x, y);
            Frames(1);
            if (ImGui.GetMouseCursor() == ImGuiMouseCursor.Hand)
                ClickOn(x, y);
        }
        Ok(
            "clicking an address opens its menu",
            placeField.GetValue(w) is Place { Ward: 12, Plot: 30, District: "Mist" },
            placeField.GetValue(w)
        );
        Frames(2);
        Shot("22-place-menu");
        Ok("nobody travels without a click", went.Count == 0);
        Press(ImGuiKey.Escape);
        w.OpenPlace(new Place("", "", 4, 9, 0, false));
        Frames(4);
        Shot("22b-place-no-area");
        Press(ImGuiKey.Escape);
        Ok(
            "zones are found by name",
            Murmur.Game.Travel.Zone("hunt is up in Middle La Noscea (12.3, 8.1)") is { Name: "Middle La Noscea", Territory: > 0, Map: > 0 },
            Murmur.Game.Travel.Zone("Middle La Noscea")
        );
        Ok("worlds are known", Murmur.Game.Travel.World("gilgamesh") == "Gilgamesh" && Murmur.Game.Travel.World("Couch") is null);
        plugin.Config.RpStyles = false;
        plugin.Config.Places = false;
        plugin.Save();
        Frames(3);
        Shot("21b-styles-off");
        plugin.Config.RpStyles = true;
        plugin.Config.Places = true;
        plugin.Save();

        w.OpenPlayer(Hale, here);
        Frames(4);
        plugin.Config.PeopleColours[$"{Hale}@{here}"] = 0xFF00FF00;
        plugin.Restyle();
        Frames(3);
        Ok(
            "a picked name colour is used",
            plugin.Theme.NameColour(Hale) == 0xFF00FF00 && Murmur.UI.Theme.Get("Paper").NameColour(Hale) == 0xFF00FF00
        );
        ClickOn(330, 448);
        for (var until = DateTime.Now.AddSeconds(0.3); DateTime.Now < until; )
            Frames(1);
        Shot("23-name-colour");
        Press(ImGuiKey.Escape, 2);

        w.Open(Convs.Near);
        w.Focus(null, "");
        Frames(3);
        Clear();
        string Shown() => (string)input.GetType().GetField("shown", Any)!.GetValue(input)!;
        int Rows() => (int)input.GetType().GetField("lines", Any)!.GetValue(input)!;
        bool Tall() => (bool)input.GetType().GetField("tall", Any)!.GetValue(input)!;
        int Caret() => (int)input.GetType().GetField("caret", Any)!.GetValue(input)!;
        void Undo()
        {
            Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Z);
            Frames(2);
        }
        Type("a short line");
        Ok("a short line stays beside the buttons", !Tall() && Rows() == 1);
        const string Story = " and then the lamps went out one by one, until only the kettle was left, muttering to itself in the dark";
        Type(Story);
        Frames(2);
        Ok(
            "a longer one wraps and grows",
            Tall() && Rows() is 2 or 3 && Text() == "a short line" + Story && Shown().Contains('\n'),
            Rows() + " " + Text()
        );
        Shot("28-grown");
        var end = Caret();
        Press(ImGuiKey.UpArrow);
        Ok("Up moves a line up, not into what was sent", Text() == "a short line" + Story && Caret() < end - 10, Caret() + " of " + end);
        Press(ImGuiKey.UpArrow, 4);
        Ok("also at the first line", Text() == "a short line" + Story, Text());
        Press(ImGuiKey.Home);
        Type("X");
        Ok("typing at the start works", Text().StartsWith("Xa short"), Text());
        Press(ImGuiKey.Backspace);
        Press(ImGuiKey.End);
        Press(ImGuiKey.DownArrow, 4);
        Press(ImGuiKey.End);
        Type("!");
        Ok("and at the end", Text() == "a short line" + Story + "!", Text());
        Type(" :smile");
        Press(ImGuiKey.Tab);
        Frames(2);
        Ok("Tab still completes", Text().EndsWith(":smile:") || Text().EndsWith(":smile: ") || Text().Contains("! :smil"), Text()[^20..]);
        Shot("28b-grown-emoji");
        for (var i = 0; i < 6; i++)
            Type(Story);
        Frames(3);
        Ok(
            "it stops growing and scrolls",
            Rows() is > 3 and < 9 && Shown().Count(c => c == '\n') + 1 > Rows(),
            Rows() + " of " + (Shown().Count(c => c == '\n') + 1)
        );
        Shot("28c-full");
        Undo();
        Ok("Ctrl+Z takes back a little", Text().Length > 100 && !Text().EndsWith("in the dark"), Text()[^15..]);
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Y);
        Frames(2);
        Ok("Ctrl+Y puts it back", Text().EndsWith("in the dark"), Text()[^15..]);
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.A);
        Press(ImGuiKey.Backspace);
        Frames(3);
        Ok("emptied, it is small again", Text() == "" && !Tall() && Rows() == 1, Text());
        plugin.Config.OtherSend = SendKey.Off;
        Type("one");
        Hold(ImGuiKey.LeftShift, ImGuiKey.ModShift, ImGuiKey.Enter);
        Frames(4);
        var none = sent.Count;
        Type("two");
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Enter);
        Frames(4);
        Type("three");
        Ok(
            "Shift+Enter and Ctrl+Enter start new messages",
            input.Parts().SequenceEqual(new[] { "one", "two", "three" }) && sent.Count == none,
            Text()
        );
        Shot("28d-messages");
        Press(ImGuiKey.Enter);
        Frames(3);
        Ok("Enter sends the first", raw.EndsWith("one (1/3)") && input.Parts().Count == 2, raw);
        Press(ImGuiKey.Enter);
        Frames(3);
        Press(ImGuiKey.Enter);
        Frames(3);
        Ok("and the rest one by one", raw.EndsWith("three (3/3)") && sent.Count == none + 3 && Text() == "", raw);
        Undo();
        Undo();
        Type("fine");
        Ok("undo after sending is safe", Text() == "fine", Text());
        Press(ImGuiKey.UpArrow);
        Ok("Up on one line brings back what was sent", Text() == "three", Text());
        Press(ImGuiKey.DownArrow);
        Ok("and Down what was being typed", Text() == "fine", Text());
        input.SetText("see https://example.com/a/very/long/address/that/does/not/fit/on/one/line/of/this/box/at/all ok", 95);
        Frames(3);
        Shot("28e-long-word");
        Type(".");
        Ok("a very long word is no trouble", Text().EndsWith("ok."), Text());
        var (ctrl, shift) = ((ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl), (ImGuiKey.LeftShift, ImGuiKey.ModShift));
        foreach (var keep in new[] { false, true })
        foreach (var key in new[] { SendKey.Ctrl, SendKey.Shift })
        {
            (plugin.Config.KeepFocus, plugin.Config.OtherSend) = (keep, key);
            var (other, line) = key == SendKey.Ctrl ? (ctrl, shift) : (shift, ctrl);
            void Begin(string what)
            {
                plugin.Window.Focus(null, "");
                Frames(4);
                input.SetText("", 0);
                Frames(2);
                Type(what);
            }
            var had = sent.Count;
            Begin("plain");
            Press(ImGuiKey.Enter);
            Frames(4);
            var stayed = input.Active;
            Begin("other");
            Hold(other.Item1, other.Item2, ImGuiKey.Enter);
            Frames(4);
            Ok(
                $"{key}+Enter sends and does the opposite, keep typing {keep}",
                sent.Count == had + 2 && raw.EndsWith("other") && Text() == "" && stayed == keep && input.Active == !keep,
                $"{sent.Count - had} {raw} {stayed} {input.Active} {Text()}"
            );
            Begin("a");
            Hold(line.Item1, line.Item2, ImGuiKey.Enter);
            Frames(4);
            Type("b");
            Ok($"{key}+Enter sends, the other starts a message", input.Parts().Count == 2 && sent.Count == had + 2, Text());
        }
        (plugin.Config.KeepFocus, plugin.Config.OtherSend) = (true, SendKey.Ctrl);
        plugin.Window.Focus(null, "");
        Frames(4);
        var tail = new Random(9);
        Clear();
        var want = "";
        for (var i = 0; i < 500; i++)
        {
            if (tail.Next(4) == 0 && want.Length > 0)
            {
                PressTwice(ImGuiKey.Backspace);
                want = want[..^1];
            }
            else
            {
                var c = tail.Next(5) == 0 ? ' ' : (char)('a' + tail.Next(26));
                ImGui.GetIO().AddInputCharacter(c);
                Frames(1);
                want += c;
            }
        }

        Frames(3);
        Ok("500 random keys end up right", Text() == want, Text() + "|" + want);
        Clear();

        w.Open(Convs.Near);
        Frames(2);
        SeString Cheer(string who, string world = "")
        {
            var b = new SeStringBuilder().AddText("Hale Winter tries to cheer ").AddText(who);
            if (world.Length > 0)
                b.AddIcon(BitmapFontIcon.CrossWorld).AddText(world);
            return b.AddText(" up.").Build();
        }
        Say(XivChatType.Say, Juno, "gather round");
        Say(XivChatType.StandardEmote, Hale, Cheer("Ada Marsh", "Sophia"));
        Say(XivChatType.StandardEmote, Hale, Cheer("Bram Holt"));
        ImGui.GetIO().AddMousePosEvent(700, 60);
        Shot("31-emotes-two");
        Say(XivChatType.StandardEmote, Hale, Cheer("you"));
        Say(XivChatType.StandardEmote, Juno, "Juno Farrow laughs.");
        foreach (var who in new[] { "Cleo Finch", "Dov Pike", "Enid Vale" })
            Say(XivChatType.StandardEmote, Hale, Cheer(who, who[0] == 'D' ? "Kujata" : ""));
        Frames(3);
        Shot("31b-emotes-many");
        var stream = w.GetType().GetField("stream", Any)!.GetValue(w)!;
        var shownBlocks = (System.Collections.IList)stream.GetType().GetField("blocks", Any)!.GetValue(stream)!;
        dynamic? Folded()
        {
            foreach (var b in shownBlocks)
            foreach (var l in (System.Collections.IEnumerable)b.GetType().GetField("Lines", Any)!.GetValue(b)!)
                if (l.GetType().GetField("Emotes", Any)!.GetValue(l) is EmoteGroup g)
                    return g;
            return null;
        }
        Ok(
            "six emotes, one line",
            Folded() is EmoteGroup { Count: 6, Targets.Count: 6 } && shownBlocks.Count > 0,
            (Folded() as EmoteGroup)?.Text()
        );
        for (var y = w.At.Y + 230; y > w.At.Y + 60; y -= 8)
        {
            ImGui.GetIO().AddMousePosEvent(w.At.X + 75, y);
            Frames(1);
        }
        Say(XivChatType.Say, Juno, "thank you!");
        Say(XivChatType.StandardEmote, Hale, Cheer("Fay Orr"));
        Frames(2);
        Ok("talk in between starts a new line", Folded() is EmoteGroup { Count: 6 });
        plugin.Config.CollapseRepeats = false;
        plugin.Save();
        Frames(3);
        Ok("folding can be off", Folded() is null);
        plugin.Config.CollapseRepeats = true;
        plugin.Save();
        Frames(3);

        byte[] list = [24, 19, 42, 37];
        plugin.Jobs.Read = () => [(Hale, here, list[0]), (Juno, here, list[1]), (Miri, here, list[2]), ("Wren Halloway", here, list[3])];
        plugin.Jobs.Refresh();
        var wrong = Svc
            .Data.GetExcelSheet<ClassJob>()
            .Where(c => c.RowId > 0 && c.Name.ExtractText().Length > 0)
            .Select(c =>
                (
                    Want: string.Concat(c.Name.ExtractText().Where(char.IsLetter)).ToLowerInvariant(),
                    Have: ((BitmapFontIcon)Murmur.Core.JobNames.Icon((byte)c.RowId)).ToString().ToLowerInvariant()
                )
            )
            .Where(c => c.Want != c.Have)
            .ToList();
        Ok("every job has its own icon", wrong.Count == 0, string.Join(", ", wrong));
        w.Open(Convs.Party);
        Frames(2);
        Say(XivChatType.Party, Hale, "pulling in five");
        Say(XivChatType.Party, Juno, "ready");
        Say(XivChatType.Alliance, Miri, "C is on the left add", 63);
        ImGui.GetIO().AddMousePosEvent(700, 60);
        Shot("30-jobs-party");
        Ok("party lines keep the job", plugin.Store.Get(Convs.Party)[^1].Job == 42 && plugin.Store.Get(Convs.Party)[^2].Job == 19);
        list[1] = 21;
        plugin.Jobs.Refresh();
        Ok("also after a job change", plugin.Store.Get(Convs.Party)[^2].Job == 19 && plugin.Jobs.Names.Of(Juno, here) == 21);
        Say(XivChatType.Say, Juno, "just talking");
        Ok("other channels know it too, for the option", plugin.Store.Get(Convs.Near)[^1].Job == 21);
        var scope = plugin.Config.Battle;
        plugin.Config.Battle = Murmur.BattleScope.Party;
        Fight(XivChatType.Healing, "Hale Winter casts Cure II.", XivChatRelationKind.PartyMember, XivChatRelationKind.PartyMember);
        Fight(
            XivChatType.Damage,
            "Juno Farrow hits the striking dummy for 1840 damage.",
            XivChatRelationKind.PartyMember,
            XivChatRelationKind.EngagedEnemy
        );
        Fight(
            XivChatType.Damage,
            "You hit the striking dummy for 2210 damage.",
            XivChatRelationKind.LocalPlayer,
            XivChatRelationKind.EngagedEnemy
        );
        w.Open(Convs.Battle);
        Frames(3);
        Shot("30b-jobs-battle");
        plugin.Config.JobIcons = false;
        plugin.Save();
        Frames(3);
        Shot("30c-jobs-off");
        plugin.Config.JobIcons = true;
        plugin.Config.Battle = scope;
        plugin.Save();

        var standing = new Murmur.Game.Standing.State(false, false, false);
        var asked = new List<string>();
        plugin.Standing.Read = () => standing;
        TestSilentLog(s => standing = standing with { Silent = s });
        plugin.Standing.Join = () =>
        {
            asked.Add("join");
            standing = standing with { InNovice = true };
        };
        plugin.Standing.Leave = () =>
        {
            asked.Add("leave");
            standing = standing with { InNovice = false };
        };
        void Settle()
        {
            for (var until = DateTime.Now.AddSeconds(0.6); DateTime.Now < until; )
                Frames(1);
        }
        bool Railed() =>
            ((IEnumerable<string>)typeof(Murmur.UI.ChatWindow).GetMethod("Rail", Any)!.Invoke(w, null)!).Contains(Convs.Novice);
        var commands = Svc
            .Data.GetExcelSheet<TextCommand>()
            .Where(c => c.Command.ExtractText() == "/afk" || c.ShortCommand.ExtractText() == "/afk")
            .ToList();
        Ok("the game has /afk", commands.Count == 1);
        Ok(
            "status 17 is away",
            Svc.Data.GetExcelSheet<OnlineStatus>().GetRow(17).Name.ExtractText().StartsWith("Away"),
            Svc.Data.GetExcelSheet<OnlineStatus>().GetRow(17).Name.ExtractText()
        );
        for (var i = 0; i < 12; i++)
            Say(XivChatType.FreeCompany, i % 2 == 0 ? Hale : Juno, "small talk " + i);
        plugin.Config.Animate = true;
        ImGui.GetIO().AddMousePosEvent(890, 550);
        w.Open(Convs.Company);
        Frames(30);
        var view = w.GetType().GetField("stream", Any)!.GetValue(w)!;
        float Glide() => (float)view.GetType().GetField("glide", Any)!.GetValue(view)!;
        double Newest()
        {
            var bl = ((System.Collections.IList)view.GetType().GetField("blocks", Any)!.GetValue(view)!)[^1]!;
            var li = (System.Collections.IList)bl.GetType().GetField("Lines", Any)!.GetValue(bl)!;
            return (double)li[^1]!.GetType().GetField("Born", Any)!.GetValue(li[^1])!;
        }
        Ok("opening a tab doesn't animate", Glide() == 0 && Newest() == 0);
        Say(XivChatType.FreeCompany, Miri, "watch this one come in");
        Frames(1);
        var glides = new List<float> { Glide() };
        Ok("a new message starts faded and lower", glides[0] > 10 && Newest() > 0, glides[0]);
        for (var i = 0; i < 4; i++)
        {
            Frames(1);
            glides.Add(Glide());
            if (i == 1)
                Paint.Save(Path.Combine(outDir, "34-coming-in.bmp"), W, H, (_, _) => new Vector3(0.3f, 0.25f, 0.22f));
        }
        Ok("and moves evenly up", glides.Zip(glides.Skip(1)).All(p => p.Second < p.First), string.Join(" ", glides));
        Say(XivChatType.FreeCompany, Miri, "and a second right behind it");
        Frames(1);
        Ok("one on top of another adds up", Glide() > glides[^1]);
        Frames(30);
        Ok("then it rests", Glide() == 0 && Newest() == 0, Glide());
        Shot("34b-came-in");
        Ok("at the very end", Paint.Letters().Contains("rightbehindit"));
        ImGui.GetIO().AddMousePosEvent(w.At.X + 200, w.At.Y + 120);
        Frames(2);
        ImGui.GetIO().AddMouseWheelEvent(0, 2);
        Frames(30);
        var above = Paint.Letters();
        Say(XivChatType.FreeCompany, Miri, "missed while reading up");
        Frames(4);
        Ok(
            "reading further up isn't disturbed",
            Glide() == 0 && !Paint.Letters().Contains("missedwhile") && Paint.Letters().Replace("1new", "") == above.Replace("1new", "")
        );
        ImGui.GetIO().AddMouseWheelEvent(0, -9);
        Frames(30);
        Ok("and the end is found again", Paint.Letters().Contains("missedwhile"));
        for (var i = 0; i < 40; i++)
        {
            Say(XivChatType.FreeCompany, i % 2 == 0 ? Hale : Juno, "rush " + i);
            Frames(1);
        }
        Frames(40);
        Ok("a rush of messages ends at the last", Glide() == 0 && Paint.Letters().Contains("rush39"), Glide());
        w.Open(Convs.Party);
        Frames(3);
        w.Open(Convs.Company);
        Frames(1);
        Ok("nor does coming back", Glide() == 0 && Newest() == 0);
        plugin.Config.Animate = false;
        Say(XivChatType.FreeCompany, Miri, "no show");
        Frames(1);
        Ok("off means at once", Glide() == 0 && Newest() == 0);

        string[] secret =
        [
            "Hale",
            "Winter",
            "Juno",
            "Farrow",
            "Miri",
            "Ashdown",
            "Wren",
            "Halloway",
            "Marsh",
            "Bram",
            "Cleo",
            "Finch",
            "Pike",
            "Vale",
            "Sophia",
            "Kujata",
        ];
        string Leaks()
        {
            Frames(2);
            var seen = Paint.Letters();
            return string.Join(", ", secret.Where(seen.Contains));
        }
        void Hidden(string where, string? picture = null)
        {
            var l = Leaks();
            Ok("no name in " + where, l.Length == 0, l);
            if (picture is not null)
                Shot(picture);
        }
        ImGui.GetIO().AddMousePosEvent(890, 550);
        w.Open(Convs.Near);
        Frames(3);
        Ok(
            "the reader can read names",
            Leaks() is var plain && plain.Contains("Hale") && plain.Contains("Farrow") && plain.Contains("Sophia"),
            plain
        );
        ClickOn(w.At.X + w.Width - 16 - (24 * 8), w.At.Y + 14);
        Ok("the button hides names", plugin.Config.HideNames && Murmur.UI.Names.Mask.On);
        ImGui.GetIO().AddMousePosEvent(890, 550);
        Hidden("Nearby", "33-hidden-near");
        Ok(
            "everything else is still there",
            Paint.Letters() is var rest
                && rest.Contains("gatherround")
                && rest.Contains("laughs")
                && rest.Contains("4others")
                && rest.Contains("justtalking"),
            Paint.Letters()
        );
        Say(XivChatType.Party, Hale, "Juno has the left, Wren takes the right");
        Say(XivChatType.Party, "Wren Halloway", "ok Hale!");
        Say(XivChatType.StandardEmote, Juno, "Juno Farrow waves to Dov Pike.");
        Say(XivChatType.TellIncoming, Miri, "psst, is Hale around?");
        foreach (var conv in new[] { Convs.Home, Convs.Party, Convs.Company, Convs.Alerts, Convs.Log, Convs.Tell(Miri, here), "ls1" })
        {
            w.Open(conv);
            Frames(3);
            Hidden(
                conv,
                conv == Convs.Party ? "33b-hidden-party"
                    : Convs.IsTell(conv) ? "33c-hidden-tell"
                    : null
            );
        }
        var battle = plugin.Config.Battle;
        plugin.Config.Battle = Murmur.BattleScope.Party;
        Fight(
            XivChatType.Healing,
            "Hale Winter casts Cure II on Juno Farrow.",
            XivChatRelationKind.PartyMember,
            XivChatRelationKind.PartyMember
        );
        w.Open(Convs.Battle);
        Frames(3);
        Hidden("Battle");
        plugin.Config.Battle = battle;
        w.Open(Convs.Near);
        Frames(3);
        var sideTab = plugin.Config.SideTab;
        var (readNear, readWatch) = (plugin.Neighbours.Read, plugin.Watchers.Read);
        plugin.Neighbours.Read = () => [new(Hale, here, 3), new(Juno, here, 8), new("Cleo Finch", "Kujata", 21)];
        plugin.Side.Show("");
        Frames(2);
        plugin.Watchers.Clock = () => DateTime.Now.AddDays(1);
        plugin.Watchers.Read = _ => [(Miri, here), ("Bram Vale", here)];
        for (var until = DateTime.Now.AddSeconds(1.2); DateTime.Now < until; )
            Frames(1);
        Ok("the lists have people", plugin.Neighbours.All.Count == 3 && plugin.Watchers.All.Any(p => p.Now), plugin.Watchers.All.Count());
        Ok("the popup is up", Paint.Letters().Contains("lookedyourway"));
        Hidden("the popup", "33j-hidden-popup");
        foreach (var tab in new[] { Murmur.UI.SidePanel.Zone, Murmur.UI.SidePanel.Looking })
        {
            plugin.Side.Show(tab);
            Frames(3);
            Hidden("the side tab " + tab, "33d-hidden-" + tab);
        }
        plugin.Side.Show(sideTab);
        (plugin.Neighbours.Read, plugin.Watchers.Read) = (readNear, readWatch);
        Frames(2);
        void Pop(string name)
        {
            typeof(Murmur.UI.ChatWindow).GetField("popup", Any)!.SetValue(w, name);
            Frames(3);
        }
        Pop("people");
        Hidden("the player filter", "33e-hidden-people");
        ClickOn(890, 550);
        w.OpenPlayer(Hale, here);
        Frames(3);
        Hidden("the player menu", "33f-hidden-menu");
        ClickOn(890, 550);
        w.OpenMessage(plugin.Store.Get(Convs.Near)[^1]);
        Frames(3);
        Hidden("the message menu");
        ClickOn(890, 550);
        w.ShowOnly(Hale, here);
        Frames(3);
        Hidden("one player only");
        w.Open(Convs.Near);
        Frames(2);
        plugin.Duel.Open((Hale, here));
        Frames(3);
        Hidden("the death roll", "33g-hidden-duel");
        plugin.Duel.IsOpen = false;
        plugin.Logs.OpenLogs();
        for (var i = 0; i < 400 && (i < 4 || plugin.Logs.Reading); i++)
        {
            Frames(1);
            Thread.Sleep(2);
        }
        Hidden("the chat logs", "33h-hidden-logs");
        links.Clear();
        ClickOn(150 + 550, 90 + 360);
        Ok(
            "nor in the text file",
            links.Count == 1 && File.ReadAllText(links[0]) is var file && file.Contains('█') && !secret.Any(file.Contains),
            links.Count == 1 ? string.Join(",", secret.Where(File.ReadAllText(links[0]).Contains)) : "not opened"
        );
        ClickOn(150 + 530, 90 + 45);
        Hidden("the logs' player list", "33i-hidden-list");
        ClickOn(300, 106);
        plugin.Logs.IsOpen = false;
        Frames(2);
        w.Focus(null, "");
        Frames(3);
        Clear();
        Type("/t m");
        Frames(2);
        Hidden("name suggestions");
        Clear();
        plugin.HideNames(false);
        Frames(3);
        Ok("and they come back", Leaks().Contains("Farrow"));

        w.Open(Convs.Near);
        Frames(3);
        ClickOn(w.At.X + w.Width - 16 - (24 * 7), w.At.Y + 14);
        var logs = plugin.Logs;
        void Ready()
        {
            Frames(2);
            for (var i = 0; i < 400 && logs.Reading; i++)
            {
                Frames(1);
                Thread.Sleep(2);
            }
            Frames(3);
        }
        void Set(string field, object? v)
        {
            typeof(Murmur.UI.LogWindow).GetField(field, Any)!.SetValue(logs, v);
            logs.Reload();
            Ready();
        }
        Ready();
        Ok("the book opens the logs", logs.IsOpen);
        Ok(
            "with today's chat",
            logs.Shown.Messages.Count > 20 && logs.Shown.Channels.Count > 2 && logs.Shown.People.Count > 2,
            logs.Shown.Messages.Count
        );
        ImGui.GetIO().AddMousePosEvent(890, 550);
        Shot("32-logs");
        var everything = logs.Shown.Messages.Count;
        var ticked = (HashSet<string>)typeof(Murmur.UI.LogWindow).GetField("channels", Any)!.GetValue(logs)!;
        ticked.Add(Convs.Party);
        Set("who", new Murmur.Store.LogReader.Person(Hale, here));
        Ok(
            "filtered by channel and player",
            logs.Shown.Messages.Count > 0
                && logs.Shown.Messages.Count < everything
                && logs.Shown.Messages.TrueForAll(m => m.Name == Hale && m.Conv == Convs.Party),
            logs.Shown.Messages.Count
        );
        Shot("32b-logs-filtered");
        var (lx, ly) = (150f, 90f); // the window is centred: 600 by 380 on 900 by 560
        ClickOn(lx + 370, ly + 45);
        Shot("32c-logs-channels");
        ClickOn(lx + 300, ly + 16);
        ClickOn(lx + 530, ly + 45);
        foreach (var ch in "jun")
        {
            ImGui.GetIO().AddInputCharacter(ch);
            Frames(1);
        }
        Shot("32d-logs-people");
        ClickOn(lx + 480, ly + 113);
        Ready();
        Ok(
            "a player picked from the list",
            logs.Shown.Messages.Count > 0 && logs.Shown.Messages.TrueForAll(m => m.Name == Juno),
            logs.Shown.Messages.Count
        );
        logs.IsOpen = true;
        Ready();
        ClickOn(lx + 530, ly + 356);
        ticked.Clear();
        Set("who", null);
        Set("regex", true);
        Set("words", "^pulling (in|now)");
        Ok(
            "regex finds by pattern",
            logs.Shown.Messages.Count > 0 && logs.Shown.Messages.TrueForAll(m => m.Text.StartsWith("pulling in")),
            logs.Shown.Messages.Count
        );
        Set("words", "pulling (in");
        Ok("and says when one isn't finished", Paint.Letters().Contains("Thispatternisn'tfinished"));
        ImGui.GetIO().AddMousePosEvent(890, 550);
        Shot("32e-logs-regex");
        Set("words", "");
        ClickOn(lx + 230, ly + 45);
        Ready();
        Ok("the button turns it off again", typeof(Murmur.UI.LogWindow).GetField("regex", Any)!.GetValue(logs) is false);
        Set("who", new Murmur.Store.LogReader.Person(Juno, here));
        var opened = links.Count;
        ClickOn(lx + 550, ly + 360);
        Ok(
            "opens as a text file",
            links.Count == opened + 1
                && links[^1].EndsWith("Chat log.txt")
                && File.ReadAllLines(links[^1]).Length == logs.Shown.Messages.Count,
            links.LastOrDefault()
        );
        Ok(
            "day names",
            Murmur.UI.LogWindow.DayName(new(2026, 12, 25), new(2026, 12, 27)) == "Fri 25 Dec"
                && Murmur.UI.LogWindow.DayName(new(2025, 12, 31), new(2026, 1, 1)) == "Yesterday"
                && Murmur.UI.LogWindow.DayName(new(2025, 12, 1), new(2026, 1, 1)) == "1 Dec 2025"
        );
        TestCalendar(logs, Ready);
        ClickOn(lx + 580, ly + 16);
        Ok("and closes", !logs.IsOpen);

        w.Search.Start("half eight");
        Frames(4);
        ImGui.GetIO().AddMousePosEvent(890, 550);
        Frames(2);
        Shot("32f-search-more");
        ClickOn(w.At.X + w.Width - 16 - 24, w.At.Y + 14);
        // Dalamud does this in the game.
        logs.OnOpen();
        Ready();
        Ok(
            "the chat's search goes on in the logs, on all days",
            logs.IsOpen
                && !w.Search.On
                && typeof(Murmur.UI.LogWindow).GetField("words", Any)!.GetValue(logs) is "half eight"
                && typeof(Murmur.UI.LogWindow).GetField("period", Any)!.GetValue(logs) is Murmur.Store.Period { IsAll: true }
                && logs.Shown.Messages.Count > 0
                && logs.Shown.Messages.TrueForAll(m => m.Text.Contains("half eight")),
            (logs.IsOpen, w.Search.On, typeof(Murmur.UI.LogWindow).GetField("words", Any)!.GetValue(logs))
        );
        Shot("32g-logs-from-search");
        logs.IsOpen = false;
        Frames(3);
        logs.OpenLogs();
        logs.OnOpen();
        Ready();
        Ok("and opens on today without it the next time", typeof(Murmur.UI.LogWindow).GetField("words", Any)!.GetValue(logs) is "");
        logs.IsOpen = false;
        Frames(3);

        w.Open(Convs.Near);
        plugin.Store.Close(Convs.Novice);
        Settle();
        Ok("no Novice tab for someone who can't join", !Railed());
        standing = standing with { Allowed = true };
        Settle();
        Ok("a mentor gets the tab", Railed());
        float Button(int fromRight) => w.At.X + w.Width - 16 - (24 * (fromRight + 1));
        ClickOn(Button(4), w.At.Y + 14);
        Frames(3);
        Ok("the moon marks you away", raw == "/afk on", raw);
        standing = standing with { Away = true };
        Settle();
        ImGui.GetIO().AddMousePosEvent(700, 60);
        Shot("29-away");
        ClickOn(Button(4), w.At.Y + 14);
        Frames(3);
        Ok("and back", raw == "/afk off", raw);
        standing = standing with { Away = false };
        w.Open(Convs.Novice);
        Settle();
        ImGui.GetIO().AddMousePosEvent(700, 60);
        Shot("29b-novice-out");
        Ok("typing goes to the Novice Network", input.Target.Chan == Chan.Novice);
        ClickOn(Button(9), w.At.Y + 14);
        Settle();
        Ok("the arrow joins", asked is ["join"], string.Join(",", asked));
        ClickOn(Button(9), w.At.Y + 14);
        Settle();
        Ok("leaving asks first", asked.Count == 1, string.Join(",", asked));
        Shot("29c-novice-leave");
        ClickOn(ImGui.GetIO().MousePos.X + 30, ImGui.GetIO().MousePos.Y + 14);
        Settle();
        Ok("then leaves", asked is ["join", "leave"], string.Join(",", asked));
        Press(ImGuiKey.Escape);
        w.Open(Convs.Party);
        standing = default;
        Settle();
        var before = sent.Count;
        ClickOn(Button(10), w.At.Y + 14);
        Settle();
        Ok(
            "no leave button without a party",
            sent.Count == before && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel)
        );
        Ok("the fold button is in its place", plugin.Config.ToolsFolded);
        plugin.Config.ToolsFolded = false;
        standing = standing with { InParty = true };
        Settle();
        ClickOn(Button(9), w.At.Y + 14);
        Settle();
        Ok("leaving the party asks first", sent.Count == before, raw);
        Shot("29d-leave-party");
        ClickOn(ImGui.GetIO().MousePos.X + 30, ImGui.GetIO().MousePos.Y + 14);
        Frames(3);
        Ok("then sends /leave once", sent.Count == before + 1 && raw == "/leave", raw);
        standing = default;
        Settle();

        w.Open(Convs.Near);
        w.Focus(null, "");
        Frames(3);
        Clear();
        int Left() => input.Room(input.Parts()).Left;
        var all = Left();
        Type("hello");
        Ok("each letter takes one", Left() == all - 5, Left());
        Type("é");
        Ok("an accent takes two", Left() == all - 7, Left());
        Shot("27-room-number");
        input.SetText(new string('a', all - 20), all - 20);
        Frames(3);
        Ok("nearly full", Left() == 20 && input.Parts().Count == 1, Left());
        Shot("27b-room-low");
        plugin.Config.RoomLeft = Murmur.RoomLeft.Bar;
        Frames(2);
        Shot("27c-room-bar");
        input.SetText(new string('a', 300) + " " + new string('b', 300), 601);
        Frames(3);
        Ok("a second message has its own room", input.Parts().Count == 2 && Left() == all - 10 - 300, Left());
        Shot("27d-room-second");
        plugin.Config.RoomLeft = Murmur.RoomLeft.Number;
        input.SetText("/echo hi", 8);
        Frames(3);
        Ok("a command counts all of its line", Left() == 492, Left());
        Clear();

        w.Open(Convs.Near);
        w.Focus(null, "");
        Frames(3);
        Clear();
        Type("start");
        plugin.Compose.Open();
        Frames(5);
        Ok("the big box takes over the text", plugin.Compose.Active && input.Text == "start", input.Text);
        Ok("no preview of plain words", !Paint.Letters().Contains("Preview"));
        input.SetText("start :fox:", 11);
        Frames(3);
        Shot("24-compose-one");
        Ok("one with an emoji has a preview in the big box", Paint.Letters().Contains("Preview"), Paint.Letters());
        input.SetText("start", 5);
        Frames(3);
        Type(" of a story");
        Ok("typing goes on at the end", input.Text == "start of a story", input.Text);
        Press(ImGuiKey.Enter);
        Type("second message");
        Ok(
            "Enter starts a new message",
            input.Parts().SequenceEqual(new[] { "start of a story", "second message" }),
            string.Join("|", input.Parts())
        );
        for (var i = 0; i < 12; i++)
            Type(" and it keeps going with more words so that it has to wrap");
        Ok(
            "long text wraps without changing",
            input.Text.EndsWith("wrap and it keeps going with more words so that it has to wrap") && !input.Text.Contains('\n'),
            input.Text[^40..]
        );
        Ok("and is counted", input.Parts().Count == 3, input.Parts().Count);
        Frames(3);
        Ok("each part says which one it is", Paint.Letters().Contains("Preview1/3"), Paint.Letters());
        Shot("24-compose");
        Press(ImGuiKey.LeftArrow, 5);
        Type("X");
        Press(ImGuiKey.Backspace);
        Frames(2);
        Ok(
            "editing in the middle leaves the rest alone",
            input.Text.EndsWith("has to wrap") && !input.Text.Contains('X'),
            input.Text[^20..]
        );
        var count = sent.Count;
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Enter);
        Frames(3);
        Ok(
            "Ctrl+Enter sends one message",
            sent.Count == count + 1 && raw.EndsWith("start of a story (1/3)"),
            raw + " " + (sent.Count - count)
        );
        Ok("the others wait", input.Parts().Count == 2 && input.PartsSent == 1, input.Parts().Count);
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Enter);
        Frames(3);
        Ok("the next one follows on", sent.Count == count + 2 && raw.EndsWith("(2/3)"), raw);
        Shot("24b-compose-part");
        plugin.Config.NumberParts = false;
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Enter);
        Frames(3);
        plugin.Config.NumberParts = true;
        Ok(
            "numbers can be off, and the box ends empty",
            sent.Count == count + 3 && !raw.EndsWith(")") && input.Text == "" && input.PartsSent == 0,
            raw
        );
        TestHeldEnter();
        Type("not sent yet");
        Press(ImGuiKey.Escape);
        Frames(3);
        Ok("Escape keeps the text", input.Text == "not sent yet", input.Text);
        plugin.Compose.IsOpen = false;
        plugin.Compose.OnClose();
        Frames(5);
        Ok("closing hands it back to the small box", Text() == "not sent yet" && input.Active, Text());
        Clear();

        w.Open(Convs.Home);
        Frames(3);
        var (was, wide) = (w.At, w.Width);
        var duty = true;
        w.InDuty = () => duty;
        for (var i = 0; i < 4; i++)
            Say(XivChatType.Party, i % 2 == 0 ? Miri : Juno, i % 2 == 0 ? "stack middle then spread" : "ok! LB on the second one");
        Frames(5);
        Ok(
            "a duty brings the small party chat",
            plugin.Config.InDutyLayout && w.View == Convs.Party && w.Width < wide,
            w.Width + " " + w.View
        );
        Say(XivChatType.Alliance, Juno, "alliance B is ready");
        Frames(3);
        Ok("alliance chat shows there too", plugin.Store.Get(Convs.Party)[^1].Text == "alliance B is ready");
        Shot("25-duty");
        w.Open(Convs.Tell(Miri, here));
        Frames(3);
        Shot("25b-duty-tell");
        w.Open(Convs.Party);
        ImGui.GetIO().AddMousePosEvent(w.At.X + 150, w.At.Y + 8);
        Frames(1);
        ImGui.GetIO().AddMouseButtonEvent(0, true);
        Frames(2);
        ImGui.GetIO().AddMousePosEvent(w.At.X + 200, w.At.Y - 32);
        Frames(3);
        ImGui.GetIO().AddMouseButtonEvent(0, false);
        Frames(2);
        var moved = w.At;
        duty = false;
        Frames(5);
        Ok(
            "and the full one comes back where it was",
            !plugin.Config.InDutyLayout && w.At == was && w.Width == wide && w.View == Convs.Home,
            w.At + " " + w.Width + " " + w.View
        );
        duty = true;
        Frames(5);
        Ok("the small one remembers its own place", w.At == moved, w.At + " " + moved);
        typeof(Murmur.UI.ChatWindow).GetField("leftDuty", Any)!.SetValue(w, true);
        Frames(5);
        Ok("its button brings the full one back for this duty", !plugin.Config.InDutyLayout && w.Width == wide, w.Width);
        duty = false;
        Frames(3);
        plugin.Config.DutyMode = false;
        duty = true;
        Frames(3);
        Ok("and it can be turned off", !plugin.Config.InDutyLayout);
        duty = false;
        plugin.Config.DutyMode = true;
        Frames(3);

        var theme = plugin.Config.Theme;
        plugin.Config.MyTheme = Murmur.UI.Theme.Get("Plum").Copy();
        plugin.Config.MyTheme.Bg = 0xFF2B1A10;
        plugin.Config.MyTheme.Side = 0xFF20130B;
        plugin.Config.MyTheme.Raise = 0xFF45301F;
        plugin.Config.MyTheme.Accent = 0xFF6BC8F5;
        plugin.Config.Theme = Murmur.UI.Theme.OwnName;
        plugin.Config.Colours["fc"] = 0xFF00A5FF;
        plugin.Restyle();
        plugin.Save();
        Frames(3);
        Ok(
            "own colours are used",
            plugin.Theme.Bg == 0xFF2B1A10
                && plugin.Theme.Colour(Murmur.UI.Theme.Key(Convs.Company) == "fc" ? Convs.Company : Convs.Party) == 0xFF00A5FF,
            Murmur.UI.Theme.Key(Convs.Company)
        );
        plugin.Settings.IsOpen = true;
        Frames(4);
        ImGui.GetIO().AddMousePosEvent(700, 540);
        Frames(1);
        Shot("26-own-theme");
        SettingsPage("Colours");
        Shot("26b-colours");
        SettingsPage("Text box");
        Shot("26c-chat");
        plugin.Settings.IsOpen = false;
        plugin.Config.Theme = theme;
        plugin.Config.Colours.Clear();
        plugin.Config.PeopleColours.Clear();
        plugin.Restyle();
        plugin.Save();
        Frames(3);
        plugin.Config.SaveHistory = true;
    }
}
