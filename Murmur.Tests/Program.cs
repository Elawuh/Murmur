using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Dalamud.Game.Text;
using Lumina;
using Lumina.Excel.Sheets;
using Lumina.Text;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using Murmur.Core;
using Murmur.Store;
using Murmur.Text;
using Murmur.UI;

Console.OutputEncoding = Encoding.UTF8;
int fails = 0,
    passes = 0;
History.Patience = TimeSpan.FromMinutes(1);
Ok("the tests run in another time zone", Elsewhere.Go());

void Ok(string what, bool good, object? got = null)
{
    if (good)
    {
        passes++;
        return;
    }
    fails++;
    Console.WriteLine($"FAIL  {what}{(got is null ? "" : $"  (got: {got})")}");
}

{
    var (menu, screen) = (new Vector2(200, 300), (Vector2.Zero, new Vector2(1920, 1080)));
    (Vector2, Vector2) chat = (new Vector2(20, 600), new Vector2(560, 450)),
        side = (new Vector2(580, 600), new Vector2(230, 300)),
        popout = (new Vector2(820, 500), new Vector2(380, 500));
    Vector2 Spot(Vector2 pointer, params (Vector2, Vector2)[] taken) => MenuSpot.Find(menu, pointer, taken, screen);
    bool Free(Vector2 at, params (Vector2, Vector2)[] taken) => taken.All(w => MenuSpot.Covered(at, menu, w) == 0);
    Ok("menu: beside the chat", Spot(new(300, 700), chat) == new Vector2(586, 700), Spot(new(300, 700), chat));
    Ok("menu: past the side tabs", Spot(new(700, 640), chat, side) == new Vector2(816, 640), Spot(new(700, 640), chat, side));
    var clear = Spot(new(700, 640), chat, side, popout);
    Ok("menu: clear of a popout as well", Free(clear, chat, side, popout), clear);
    (Vector2, Vector2) right = (new Vector2(1340, 600), new Vector2(560, 450)),
        onLeft = (new Vector2(1110, 600), new Vector2(230, 300));
    Ok(
        "menu: to the left at the right edge",
        Spot(new(1200, 640), right, onLeft) == new Vector2(904, 640),
        Spot(new(1200, 640), right, onLeft)
    );
    var low = Spot(new(700, 1070), chat);
    Ok("menu: stays on the screen", low.Y == 780 && Free(low, chat), low);
    var full = Spot(new(900, 500), (Vector2.Zero, new Vector2(1920, 1080)));
    Ok("menu: on the screen when there is no room at all", full is { X: >= 0 and <= 1720, Y: >= 0 and <= 780 }, full);
}

{
    var usual = Sources.FromBefore([], false);
    Ok(
        "home: as before for someone who changed nothing",
        usual.SequenceEqual(Sources.AtFirst) && usual.Contains("cw8"),
        string.Join(",", usual)
    );
    Ok("home: nothing new by itself", !usual.Exists(s => s is Sources.Tells or Convs.Alerts or Convs.Log or Convs.Battle or Convs.Novice));
    var less = Sources.FromBefore([Convs.Near, Convs.Party, "ls2"], true);
    Ok(
        "home: keeps what was left out",
        !less.Exists(s => s is Sources.Say or Sources.Yell or Sources.Emote or Sources.Alliance or Convs.Party or "ls2")
    );
    Ok("home: and tells", less.Contains(Sources.Tells) && less.Contains(Convs.Company) && less.Contains("ls1"));
}

{
    string[] usual = ["home", "say", "fc", "tells", "alerts"];
    string Order(params string[] own) => string.Join(" ", TabOrder.Of(own, usual));
    Ok("tab order: as usual without one", Order() == "home say fc tells alerts", Order());
    Ok(
        "tab order: a new tab comes after its neighbour",
        Order("alerts", "fc", "home", "say") == "alerts fc tells home say",
        Order("alerts", "fc", "home", "say")
    );
    Ok(
        "tab order: hidden ones keep their place",
        Order("say", "party", "home", "fc", "tells", "alerts") == "say party home fc tells alerts"
    );
    var all = new List<string> { "home", "say", "party", "fc", "tells", "alerts" };
    string Moved(string key, int to) => string.Join(" ", TabOrder.Move(all, key, usual.Where(k => k != key).ToList(), to));
    Ok("tab order: to the top", Moved("alerts", 0) == "alerts home say party fc tells", Moved("alerts", 0));
    Ok("tab order: to the end", Moved("home", 4) == "say party fc tells alerts home", Moved("home", 4));
    Ok("tab order: in between", Moved("home", 2) == "say party fc home tells alerts", Moved("home", 2));
    Ok("tab order: all tells are one", TabOrder.Key(Convs.Tell("Juno Farrow", "Omega")) == TabOrder.Tells && TabOrder.Key("fc") == "fc");
}

{
    List<string> from = ["say", "log"];
    Ok("kinds: a whole one has them all", Kind.Has(from, "log:loot") && Kind.Has(from, "log") && !Kind.Has(from, "alerts:echo"));
    from = Kind.Switch(from, "log:loot", false);
    Ok(
        "kinds: one less",
        !Kind.Has(from, "log:loot") && Kind.Has(from, "log:errors") && !from.Contains("log") && from.Contains("say"),
        string.Join(",", from)
    );
    Ok("kinds: still some of it", Kind.HasSome(from, "log") && !Kind.HasSome(from, "alerts"));
    from = Kind.Switch(from, "log:loot", true);
    Ok("kinds: all of them is the whole again", from is ["say", "log"], string.Join(",", from));
    from = Kind.Switch(Kind.Switch(from, "alerts:debug", true), "log", false);
    Ok("kinds: the whole at once", from is ["say", "alerts:debug"], string.Join(",", from));
    Ok(
        "kinds: others are just on or off",
        Kind.Switch(from, "say", false) is ["alerts:debug"] && Kind.Switch(from, "say", true).Count(f => f == "say") == 1
    );
    Ok(
        "kinds: every type has one",
        Enum.GetValues<XivChatType>().Where(t => Convs.For(t) is Convs.Alerts or Convs.Log).All(t => Kind.Of(Convs.For(t), t).Contains(':'))
    );
}

CommandParser.Result P(string s) => CommandParser.Parse(s);
Ok("/fc hello", P("/fc hello") is { Kind: CommandParser.Kind.Channel, Target.Chan: Chan.FreeCompany, Rest: "hello" });
Ok("/p with only a space", P("/p ") is { Target.Chan: Chan.Party, Rest: "" });
Ok("/fc without a space does nothing yet", P("/fc").Kind == CommandParser.Kind.None);
Ok("/r hi", P("/r hi") is { Kind: CommandParser.Kind.Reply, Rest: "hi" });
Ok("/reply hi", P("/reply hi").Kind == CommandParser.Kind.Reply);
Ok("/cwl3", P("/cwl3 x") is { Target: { Chan: Chan.CrossLinkshell, Index: 3 } });
Ok("/linkshell8", P("/linkshell8 x") is { Target: { Chan: Chan.Linkshell, Index: 8 } });
Ok("/l9 isn't a channel", P("/l9 x").Kind == CommandParser.Kind.None);
Ok("/t with a world", P("/t Y'mhitra Rhul@Gilgamesh hey") is { Target: { Name: "Y'mhitra Rhul", World: "Gilgamesh" }, Rest: "hey" });
Ok("/t half typed", P("/t Y'mhitra Rh").Kind == CommandParser.Kind.None);
Ok("/pat isn't party", P("/pat motion").Kind == CommandParser.Kind.None);
Ok("tell round trip", Convs.ReplyTarget(Convs.Tell("A'b Cd", "Gilgamesh")) is { Name: "A'b Cd", World: "Gilgamesh" });
for (var i = 1; i <= 8; i++)
{
    var ls = Enum.Parse<XivChatType>("Ls" + i);
    var cw = Enum.Parse<XivChatType>("CrossLinkShell" + i);
    Ok($"linkshell {i}", Convs.For(ls) == "ls" + i, Convs.For(ls));
    Ok($"cross-world linkshell {i}", Convs.For(cw) == "cw" + i, Convs.For(cw));
}
foreach (var t in Enum.GetValues<XivChatType>())
    if (Convs.IsTellType(t))
        Ok("tell type isn't filed elsewhere: " + t, Convs.For(t) == Convs.Log);

var bytes = (string s) => Encoding.UTF8.GetByteCount(s);
var post = string.Join(' ', Enumerable.Repeat("lantern-light", 80));
var parts = Splitter.Split(post, 490, bytes);
Ok("long post splits", parts.Count == 3, parts.Count);
Ok("every part fits, numbered", parts.Select((p, i) => Splitter.Number(p, i + 1, parts.Count)).All(p => bytes(p) <= 490));
Ok("nothing lost", string.Join(' ', parts) == post);
Ok("short text untouched", Splitter.Split(" hi ", 490, bytes) is ["hi"]);
Ok(
    "one huge word",
    Splitter.Split(new string('é', 900), 490, bytes) is { Count: > 3 } big
        && string.Concat(big) == new string('é', 900)
        && big.All(b => bytes(b) <= 490)
);
Ok(
    "emoji pairs not cut",
    Splitter.Split(string.Concat(Enumerable.Repeat("😄", 300)), 490, bytes).All(p => !p.Contains('\uFFFD') && !char.IsLowSurrogate(p[0]))
);
Ok("phrase kept whole", Splitter.Split(new string('a', 470) + " «Nice to meet you.» end", 490, bytes)[1].StartsWith("«Nice to meet you.»"));

{
    var d = new Duel("Hale Winter", "Gilgamesh", 999);
    Roll Me(int v, int max) => new(true, "", "Random! You roll a " + v, v, max);
    Roll Them(int v, int max, string who = "Hale Winter") => new(false, "", $"Random! {who} rolls a {v} (out of {max}).", v, max);
    Ok("either may start", d.MyTurn && d.Next == 999);
    Ok("strangers are ignored", !d.Add(Them(5, 999, "Corin Bly")) && d.Rolls.Count == 0);
    Ok("I open", d.Add(Me(700, 999)) && !d.MyTurn && d.Next == 700);
    Ok("wrong range doesn't count", d.Add(Them(50, 999)) && d.Rolls.Count == 1 && d.Note.Contains("not 700"), d.Note);
    Ok("rolling twice doesn't count", d.Add(Me(20, 700)) && d.Rolls.Count == 1 && d.Note.Contains("out of turn"), d.Note);
    Ok("they answer", d.Add(Them(61, 700)) && d.MyTurn && d.Next == 61 && d.Note == "");
    Ok(
        "dice and random mix",
        d.Add(Me(9, 61)) && d.Add(new Roll(false, "Hale Winter", "Random! (1-9) 1", 1, 9)) && d.Over && d.Won == 1 && d.Lost == 0
    );
    Ok("the next roll starts a new game", d.Add(Them(300, 500)) && d.Rolls.Count == 1 && d.MyTurn && d.Next == 300);
    Ok("losing counts", d.Add(Me(1, 300)) && d is { Over: true, Lost: 1, Won: 1 });
    Ok("a dice roll by someone else is ignored", !d.Add(new Roll(false, "Corin Bly", "Random! (1-999) 7", 7, 999)));
    foreach (var n in new[] { "Hale W.", "H. Winter", "H. W." })
        Ok("short name " + n, Duel.Mentions($"Random! {n} rolls a 5.", "Hale Winter"));
    Ok(
        "reads dice",
        Duel.ReadDice("Random! (1-61) 40") == (40, 61)
            && Duel.ReadDice("Random! 412") == (412, 999)
            && Duel.ReadDice("Random! (1-61) 99") is null
            && Duel.ReadDice("no") is null
    );
    var real = new Lumina.Text.SeStringBuilder()
        .AppendIcon(54)
        .Append("Random! (1-61) ")
        .AppendIcon(73)
        .Append("40")
        .AppendIcon(55)
        .ToArray();
    Ok("real dice are recognised", MessageText.Dice(real, "Random!") == "Random! (1-61) 40", MessageText.Dice(real, "Random!") ?? "null");
    Ok("typed dice are not", MessageText.Dice("Random! (1-61) 1"u8, "Random!") is null);
    Ok(
        "a phrase isn't dice",
        MessageText.Dice(MessageText.AppendPhrase(new Lumina.Text.SeStringBuilder(), "Level 50").ToArray(), "Random!") is null
    );
}

var dr = new DeathRoll();
var now = DateTime.Now;
Ok("reads roll and range", DeathRoll.Read("Random! Hale Winter rolls a 17 (out of 18).", "Hale Winter") == (17, 18));
Ok("reads plain roll", DeathRoll.Read("Random! Hale Winter rolls a 23.", "Hale Winter") == (23, 999));
Ok("chain ends at 1", dr.Add(17, 18, now) is null && dr.Add(5, 17, now) is null && dr.Add(1, 5, now) is [17, 5, 1]);
Ok("unrelated rolls don't chain", dr.Add(50, 100, now) is null && dr.Add(1, 100, now) is null);
Ok(
    "two games at once",
    dr.Add(600, 999, now) is null
        && dr.Add(300, 999, now) is null
        && dr.Add(40, 600, now) is null
        && dr.Add(20, 300, now) is null
        && dr.Add(1, 40, now) is [600, 40, 1]
        && dr.Add(1, 20, now) is [300, 20, 1]
);
Ok(
    "a stranger's answer doesn't end it",
    dr.Add(640, 999, now) is null && dr.Add(12, 640, now) is null && dr.Add(211, 640, now) is null && dr.Add(1, 211, now) is [640, 211, 1]
);
Ok("an old game is over", dr.Add(80, 999, now) is null && dr.Add(9, 80, now) is null && dr.Add(1, 9, now.AddMinutes(6)) is null);

Ok("a link's site", WebLink.Read("https://www.example.com/venue?x=1") == new WebLink("example.com", ""));
Ok("a disguised one", WebLink.Read("https://example.com@bad.test/a") is { Site: "bad.test", Warning.Length: > 0 });
Ok("foreign letters", WebLink.Read("https://ex\u0430mple.com/") is { Warning.Length: > 0 } odd && odd.Site.StartsWith("xn--"));
Ok("not an address", WebLink.Read("https://:::") is { Site: "" });

{
    const string Hale = "Hale Winter";
    var start = DateTime.Now;
    Roll Me(int v, int max) => new(true, "", "Random! You roll a " + v, v, max);
    Roll Random(int v, int max, string who = Hale) => new(false, "", $"Random! {who} rolls a {v} (out of {max}).", v, max);
    Roll Dice(int v, int max, string who = Hale) => new(false, who, $"Random! (1-{max}) {v}", v, max);
    string Found(double minutesLater, params Roll[] rolls)
    {
        var log = new RollLog();
        for (var i = 0; i < rolls.Length; i++)
            log.Add(rolls[i], start.AddSeconds(i * 5));
        return string.Join(' ', log.With(Hale, start.AddMinutes(minutesLater)).Select(r => (r.Mine ? "me" : "them") + r.Value));
    }

    Ok("their first roll is picked up", Found(1, Dice(875, 999)) == "them875", Found(1, Dice(875, 999)));
    var mixed = Found(1, Dice(875, 999), Me(114, 875), Dice(36, 114), Random(109, 114), Me(6, 36));
    Ok("a mixed game with a stray roll in it", mixed == "them875 me114 them36 me6", mixed);
    Ok("the one I started, once they answer", Found(1, Me(744, 999), Random(698, 744)) == "me744 them698");
    Ok("my roll alone could be for anyone", Found(1, Me(744, 999)) == "");
    Ok("somebody else's isn't theirs", Found(1, Dice(875, 999, "Corin Bly"), Random(20, 999, "Corin Bly")) == "");
    Ok("a roll in a game with someone else isn't for me", Found(1, Random(700, 999), Random(61, 700, "Corin Bly"), Random(9, 61)) == "");
    Ok("nor one that someone else answered", Found(1, Dice(700, 999), Dice(61, 700, "Corin Bly")) == "");
    Ok("a finished game stays finished", Found(1, Dice(50, 999), Me(1, 50)) == "");
    Ok("the next one after it counts", Found(1, Dice(50, 999), Me(1, 50), Dice(400, 999)) == "them400");
    Ok("their newest first roll counts", Found(1, Dice(50, 100), Dice(400, 999)) == "them400");
    Ok("an old one doesn't", Found(8, Dice(875, 999)) == "");
    Ok("rolling against someone else in between", Found(1, Dice(875, 999), Me(30, 200), Me(114, 875)) == "them875 me114");
}

int M(string s, out string g) => Emoji.Match(Encoding.UTF8.GetBytes(s), out g);
Ok("shortcode", M(":smile: hi", out var g1) == 7 && g1 == "1f604");
Ok("alias", M(":+1:", out var g2) == 4 && g2 == "1f44d");
Ok("a time isn't emoji", M(":30:45", out _) == 0);
Ok("unknown name", M(":nothing:", out _) == 0);
Ok("plain heart suit is text", M("♥", out _) == 0);
Ok("red heart", M("❤️!", out _) == 6);
Ok("family joined", M("👨‍👩‍👧x", out _) == bytes("👨‍👩‍👧"));
Ok("skin tone", M("👋🏽x", out var g3) == 8 && g3 == "1f44b-1f3fd", g3);
Ok("flag", M("🇬🇧🇬🇧", out _) == 8);
Ok("keycap", M("1️⃣x", out _) == 7);
Ok("digit is text", M("12", out _) == 0);
Ok("to shortcodes", Emoji.ToShortcodes("hi 😄 all ❤️") == "hi :smile: all :heart:", Emoji.ToShortcodes("hi 😄 all ❤️"));
Ok("text kept", Emoji.ToShortcodes("10:30 :smile: ♥") == "10:30 :smile: ♥");
Ok(
    "names are unique",
    Emoji.All.Select(e => e.Name).Distinct().Count() == Emoji.All.Count,
    string.Join(',', Emoji.All.GroupBy(e => e.Name).Where(x => x.Count() > 1).Select(x => x.Key))
);
foreach (var e in Emoji.All)
{
    var ch = string.Concat(e.File.Split('-').Select(h => char.ConvertFromUtf32(Convert.ToInt32(h, 16))));
    if (e.File.Split('-').Length == 1 && Convert.ToInt32(e.File, 16) < 0x1F000)
        ch += "\uFE0F";
    if (M(ch, out var f) != bytes(ch) || f != e.File)
        Ok($"recognised: {e.Name} {e.File}", false, f);
}
Ok("found by meaning", Emoji.Search("happy").Any());
Console.WriteLine($"{Emoji.All.Count} emoji");

var style = new MessageText.Style(0xFF96ABFF, 0xFFF0DC8F);
string Macro(byte[] b) => new ReadOnlySeStringSpan(b).ToMacroString();
byte[] Body(ReadOnlySpan<byte> raw, out List<string> urls, params string[] words)
{
    var sb = new SeStringBuilder();
    urls = [];
    MessageText.AppendBody(sb, raw, words, style, urls);
    return sb.ToArray();
}
string LinkText(byte[] b)
{
    var (inside, said) = (false, "");
    foreach (var p in new ReadOnlySeStringSpan(b))
        if (p.Type == ReadOnlySePayloadType.Text)
            said += inside ? Encoding.UTF8.GetString(p.Body) : "";
        else if (p.MacroCode == MacroCode.Link)
            inside = p.TryGetExpression(out var e) && e.TryGetUInt(out var kind) && kind == (uint)MessageText.UrlLink;
    return said;
}

// How many colours are still on at the end, by the two ways of writing them.
(int, int) Colours(byte[] b)
{
    var (plain, game) = (0, 0);
    foreach (var p in new ReadOnlySeStringSpan(b))
        if (p.Type == ReadOnlySePayloadType.Macro && p.MacroCode == MacroCode.Color)
            plain += p.TryGetExpression(out var e) && e.TryGetUInt(out _) ? 1 : -1;
        else if (p.Type == ReadOnlySePayloadType.Macro && p.MacroCode == MacroCode.ColorType)
            game += p.TryGetExpression(out var e) && e.TryGetUInt(out var n) && n > 0 ? 1 : -1;
    return (plain, game);
}
var alert = new Dalamud.Game.Text.SeStringHandling.SeStringBuilder()
    .AddText("hey ")
    .AddUiForeground("Wren", 500)
    .AddText(" and Wren")
    .Build()
    .Encode();
var outAlert = Body(alert, out _, "Wren");
Ok(
    "another plugin's highlight is untouched",
    outAlert.AsSpan().IndexOf(alert.AsSpan(0, alert.Length - " and Wren".Length)) == 0,
    Macro(outAlert)
);
Ok("own highlight still works after it", Macro(outAlert).Split("<color(").Length == 3, Macro(outAlert));
Ok("text is the same", MessageText.Plain(outAlert) == "hey Wren and Wren");

foreach (
    var (said, tag, rest) in new[]
    {
        ("[Lifestream] Done", "Lifestream", "Done"),
        ("[Oh Teacup!]: hi", "Oh Teacup!", "hi"),
        ("[Lifestream]", "", ""),
        ("Done [Lifestream]", "", ""),
        ("[] hm", "", ""),
        ("[" + new string('a', 60) + "] long", "", ""),
    }
)
{
    Ok("plugin tag: " + said, PluginTag.Read(said) == tag, PluginTag.Read(said));
    if (tag.Length > 0)
        Ok("plugin tag taken off: " + said, MessageText.Plain(PluginTag.Remove(Encoding.UTF8.GetBytes(said))) == rest);
}
Ok("plugin names are matched loosely", PluginTag.Key("Oh Teacup!") == PluginTag.Key("OhTeacup"));
var glow = new Dalamud.Game.Text.SeStringHandling.SeStringBuilder().AddUiGlow("glow", 37).AddText(" x").Build().Encode();
Ok("glow survives", Macro(Body(glow, out _)) == Macro(glow), Macro(Body(glow, out _)));
Body("see https://example.com/a?b=1. ok"u8, out var urls1);
Ok("web address found, full stop left out", urls1 is ["https://example.com/a?b=1"], string.Join('|', urls1));
foreach (
    var (what, pieces, link, rest) in new[]
    {
        (
            "in the middle",
            new[] { "try https://example.com/", "*wren", "/plugins/main.json now" },
            "https://example.com/wren/plugins/main.json",
            " now"
        ),
        ("twice", ["www.example.com/", "*wren", "/", "*wren", "/a"], "https://www.example.com/wren/wren/a", ""),
        ("at the end", ["https://example.com/", "*wren", " and"], "https://example.com/wren", " and"),
        ("at the start", ["*https", "://example.com/a. ok"], "https://example.com/a", ". ok"),
        ("beside it", ["*wren", " https://example.com/a ", "*wren"], "https://example.com/a", " wren"),
    }
)
{
    var said = new Dalamud.Game.Text.SeStringHandling.SeStringBuilder();
    foreach (var piece in pieces)
        _ = piece[0] == '*' ? said.AddUiForeground(piece[1..], 500) : said.AddText(piece);
    var made = Body(said.Build().Encode(), out var found, "Wren");
    var all = string.Concat(pieces.Select(x => x.TrimStart('*')));
    Ok(
        "a highlight leaves a link whole, " + what,
        found is [var one]
            && one == link
            && MessageText.Plain(made) == all
            && all.EndsWith(rest)
            && LinkText(made) == link.Replace("https://www", "www"),
        $"{string.Join('|', found)} {Macro(made)}"
    );
    Ok("and its colours still end, " + what, Colours(made) == (0, 0), Macro(made));
}
Ok("whole words only", MessageText.Find("Wrench and wren", ["Wren"]) == (11, 4));
Ok(
    "cut-off link is closed",
    Macro(Body(new SeStringBuilder().PushLinkCharacter("A B").Append("x").ToArray()[..^0], out _)).Contains("link")
);

var path = Environment.GetEnvironmentVariable("FFXIV_PATH") ?? @"C:\FINAL FANTASY XIV - A Realm Reborn";
var sq = Path.Combine(path, "game", "sqpack");
if (Directory.Exists(sq))
{
    var game = new GameData(sq, new LuminaOptions { PanicOnSheetChecksumMismatch = false });
    ModdedEmoteTests.Run((what, good, got) => Ok(what, good, got), game);
    foreach (
        var file in new[] { "chara/human/c0101/obj/body/b0001/model/c0101b0001_top.mdl", "chara/equipment/e0100/model/c0101e0100_top.mdl" }
    )
    {
        var model = game.GetFile(file)!.Data;
        var (size, triangles) = ModCost.ReadModel(model);
        uint At(int at) => BitConverter.ToUInt32(model, at);
        var end = Enumerable.Range(0, 3).Max(i => At(28 + (i * 4)) + At(52 + (i * 4)));
        Ok("model: the buffers end where the file does " + file, end == model.Length, $"{end} of {model.Length}");
        Ok("model: vertices are followed by indices " + file, At(16) + At(40) == At(28), $"{At(16)}+{At(40)}, {At(28)}");
        Ok("model: sizes make sense " + file, size > 0 && size < model.Length && triangles is > 100 and < 20000, (size, triangles));
    }
    var at = new AutoTranslate(game.Excel, s => s.ExtractText());
    Console.WriteLine($"{at.All.Count} auto-translate phrases in {at.All.Select(p => p.GroupId).Distinct().Count()} groups");
    Ok("dictionary is full", at.All.Count > 3000, at.All.Count);
    Ok("has common phrases", at.TryGet("Hello!", out _) && at.TryGet("Nice to meet you.", out _));
    at.TryGet("Hello!", out var hello);
    var enc = AutoTranslate.Encode(hello);
    var ours = Convert.ToHexString(enc);
    var dalamud = Convert.ToHexString(
        new Dalamud.Game.Text.SeStringHandling.Payloads.AutoTranslatePayload(hello.GroupId, hello.Key).Encode()
    );
    Ok("encodes exactly as Dalamud does", ours == dalamud, ours + " / " + dalamud);
    var line = at.Encode("hi «Hello!» «not a phrase» «Nice to meet you.»", Encoding.UTF8.GetBytes);
    Ok(
        "two phrases, one left alone",
        new ReadOnlySeString(line).Count(p => p.Type == ReadOnlySePayloadType.Macro) == 2
            && Encoding.UTF8.GetString(line).Contains("«not a phrase»")
    );
    Ok("Japanese language is a phrase", at.TryGet("Japanese language", out _));
    Ok("neighbouring phrases", at.Parse("«Hello!»«Hello!»").Count(x => x.Phrase is not null) == 2);
    var shown = MessageText.Resolve(line, s =>
    {
        s.First().TryGetExpression(out _, out var k);
        k.TryGetUInt(out var key);
        return game.GetExcelSheet<Completion>()!.GetRow(key).Text;
    });
    Ok(
        "shown with its text",
        MessageText.Plain(shown).Contains("Hello!") && Macro(shown).Contains("<icon(54)>Hello!<icon(55)>"),
        Macro(shown)
    );
    foreach (var grp in at.All.GroupBy(p => p.GroupId))
        if (grp.Any(p => p.Text.Contains('»')))
            Console.WriteLine("note: phrase with » in group " + grp.Key);

    var cmds = game.GetExcelSheet<TextCommand>()!
        .SelectMany(c => new[] { c.Command, c.ShortCommand, c.Alias, c.ShortAlias })
        .Select(c => c.ExtractText())
        .Where(c => c.Length > 0)
        .ToHashSet();
    var targets = Enum.GetValues<Chan>()
        .Where(c => c is not (Chan.Linkshell or Chan.CrossLinkshell))
        .Select(c => new Target(c, 0, "A B", "C"))
        .Concat(Enumerable.Range(1, 8).SelectMany(i => new[] { new Target(Chan.Linkshell, i), new Target(Chan.CrossLinkshell, i) }));
    foreach (var t in targets)
        Ok("game knows " + t.Prefix, cmds.Contains(t.Prefix.Split(' ')[0]));
    foreach (var c in new[] { "/r", "/reply", "/s", "/y", "/sh", "/p", "/a", "/fc", "/l1", "/cwl1", "/t", "/e", "/b", "/n", "/pt" })
        Ok(
            "short form " + c,
            cmds.Contains(c) && P(c + (c == "/t" ? " A B@C x" : " x")).Kind != CommandParser.Kind.None,
            cmds.Contains(c) ? "not parsed" : "not in game"
        );
    Ok("emotes have commands", game.GetExcelSheet<Emote>()!.Count(e => e.TextCommand.RowId != 0) > 150);

    var tab = new Completer(
        at,
        () => [new("/pat", "Pat", true), new("/party", "", false), new("/p", "/party", false), new("/aback", "", true)],
        () => [("Miri Ashdown", "Gilgamesh"), ("Juno Farrow", "Leviathan")]
    );
    Ok("/pa", tab.Find("/pa", false).Items.Select(i => i.Label).SequenceEqual(["/pat", "/party"]));
    Ok("emoji opens by itself", tab.Find("so :smi", false) is { Start: 3, Items: [{ Kind: SuggestKind.Emoji }, ..] });
    Ok("not inside a time", tab.Find("at 10:30", false).Items.Count == 0);
    Ok("plain words wait for Tab", tab.Find("hello", false).Items.Count == 0);
    Ok(
        "Tab on a word",
        tab.Find("oh hello", true).Items.Any(i => i.Insert == "«Hello!» "),
        string.Join('|', tab.Find("oh hello", true).Items.Take(5).Select(i => i.Label))
    );
    Ok(
        "phrase of several words",
        tab.Find("hi nice to me", true) is { Start: 3 } r3 && r3.Items[0].Label == "Nice to meet you.",
        tab.Find("hi nice to me", true).Start + tab.Find("hi nice to me", true).Items.FirstOrDefault()?.Label
    );
    Ok("player name", tab.Find("hey mir", true).Items[0] is { Kind: SuggestKind.Player, Insert: "Miri Ashdown " });
    Ok("/t name", tab.Find("/t mir", false).Items[0].Insert == "Miri Ashdown@Gilgamesh ");
    var called = new Completer(at, () => [], () => [("Miri Ashdown", "Gilgamesh")], nicknames: (_, _) => "Bee");
    Ok(
        "/t nickname",
        called.Find("/t be", false).Items is [{ Label: "Miri Ashdown", Detail: "Bee · Gilgamesh", Insert: "Miri Ashdown@Gilgamesh " }]
    );
    Ok("/t name of someone with a nickname", called.Find("/t mir", false).Items.Count == 1);
    Ok("placeholders", tab.Find("over <po", false).Items is [{ Label: "<pos>" }]);
    Ok(
        "placeholders: who they stand for",
        string.Join(" ", Placeholders.In("<t> <T> <hp> <1> a<b >c <bogus> <t>")) == "<t> <T> <1>",
        string.Join(" ", Placeholders.In("<t> <T> <hp> <1> a<b >c <bogus> <t>"))
    );
    Suggestion Word(SuggestKind kind, string label, string detail, string? insert = null) => new(kind, label, detail, insert ?? label);
    var trips = new Trips(
        [Word(SuggestKind.Address, "Moonlit Tavern", "Siren, Mist, Ward 5, Plot 10", "Siren Mist w5 p10")],
        [
            Word(SuggestKind.World, "Siren", "Aether"),
            Word(SuggestKind.World, "Midgardsormr", "Aether"),
            Word(SuggestKind.World, "Aether", "Any world there"),
        ],
        [
            Word(SuggestKind.Place, "Limsa Lominsa Lower Decks", "", "tp Limsa Lominsa Lower Decks"),
            Word(SuggestKind.Place, "Horizon", "Western Thanalan", "tp Horizon"),
        ],
        [Word(SuggestKind.Player, "Juno Farrow", ""), Word(SuggestKind.Player, "Miri Ashdown", "")]
    );
    var on = true;
    var travel = new Completer(at, () => [new("/li", "", false)], () => [], () => on ? trips : null);
    string Typed(string text, int i = 0) =>
        travel.Find(text, false) is { } r && r.Items.Count > i ? text[..r.Start] + r.Items[i].Insert : "nothing";
    var open = travel.Find("/li ", false).Items;
    Ok(
        "/li lists shortcuts, addresses and worlds",
        open[0].Label == "mb" && open.Any(i => i.Label == "Moonlit Tavern") && open.Any(i => i.Label == "Siren")
    );
    Ok("/li keeps places and two-word shortcuts for later", open.All(i => i.Kind != SuggestKind.Place && !i.Label.Contains("gc ")));
    Ok("/li world", Typed("/li sir") == "/li Siren", Typed("/li sir"));
    Ok("/li place by any word", Typed("/li lower") == "/li tp Limsa Lominsa Lower Decks", Typed("/li lower"));
    Ok("/li place by its zone", Typed("/li thanalan") == "/li tp Horizon", Typed("/li thanalan"));
    Ok(
        "/li tp only has places",
        travel.Find("/li tp ", false).Items.All(i => i.Kind == SuggestKind.Place) && Typed("/li tp hor") == "/li tp Horizon"
    );
    Ok("/li address by name", Typed("/li tavern") == "/li Siren Mist w5 p10", Typed("/li tavern"));
    Ok("/li shortcut by another word", Typed("/li apart") == "/li apt" && Typed("/li moon", 1) == "/li cosmic", Typed("/li moon", 1));
    Ok("/li Grand Company by name", Typed("/li gc f") == "/li gc Flames", Typed("/li gc f"));
    Ok("/li friend's estate", Typed("/li f") == "/li fc" || Typed("/li f") == "/li f ", Typed("/li f"));
    Ok(
        "/li f goes on to friends",
        Typed("/li f ash") == "/li f Miri Ashdown" && Typed("/li fa juno") == "/li fa Juno Farrow",
        Typed("/li f ash")
    );
    Ok(
        "/li world and then a place",
        Typed("/li Siren m") == "/li Siren, mb" && Typed("/li siren, hori") == "/li siren, tp Horizon",
        Typed("/li siren, hori")
    );
    Ok("/li in capitals and in full", Typed("/LI sir") == "/LI Siren" && Typed("/lifestream sir") == "/lifestream Siren");
    Ok("/li with nothing that fits", travel.Find("/li zzz", false).Items.Count == 0);
    on = false;
    Ok("/li without Lifestream", travel.Find("/li sir", false).Items.Count == 0);
    var about = """
        Open the kiln window
        /kl - alias for /kiln
        /kiln lists → Open your lists.
        /kiln lists <ID> → Open one list.
        /kiln e|enable - turn it on
        /kiln repeat start|stop → Starts or stops it.
        /kiln heat [on|off] - Keep it warm
        /kiln relog Character Name@World - change to them
        /kiln fire <1-10> [quick] - Fire it.
        "/kiln reset" to start over
        /kiln Stop
        /other thing - not this plugin's
        Use /kiln lists to begin. For more, ask.
        """;
    var kiln = new CommandHelp(CommandHelp.Read(about, ["/kiln", "/kl"]));
    var asks = new Completer(at, () => [], () => [], null, c => c is "/kiln" or "/kl" ? kiln : null);
    string Labels(string text) => string.Join(",", asks.Find(text, false).Items.Select(i => i.Label));
    string Picked(string text, int i = 0) =>
        asks.Find(text, false) is { } r && r.Items.Count > i ? text[..r.Start] + r.Items[i].Insert : "nothing";
    Ok(
        "help: every option",
        Labels("/kiln ")
            == "lists,lists <ID>,enable,repeat start,repeat stop,heat on,heat off,relog Character Name@World,fire <1-10> [quick],reset,Stop",
        Labels("/kiln ")
    );
    Ok("help: what it does", asks.Find("/kiln li", false).Items[0].Detail == "Open your lists.");
    Ok(
        "help: fills in the words, not the blanks",
        Picked("/kiln fi") == "/kiln fire " && Picked("/kiln rel") == "/kiln relog ",
        Picked("/kiln fi")
    );
    Ok("help: two words", Picked("/kiln repeat st", 1) == "/kiln repeat stop", Picked("/kiln repeat st", 1));
    Ok("help: also for the short command", Picked("/kl HEAT of") == "/kl heat off", Picked("/kl HEAT of"));
    Ok("help: nothing once the blank is being filled in", Labels("/kiln fire 3") == "" && Labels("/kiln nonsense") == "");
    Ok("help: the rest still works after it", asks.Find("/kiln fire <po", false).Items is [{ Label: "<pos>" }]);
    Ok("help: other commands have none", Labels("/say li") == "");
    string Told(string text, params string[] names)
    {
        var read = new CommandHelp(CommandHelp.Read(text, names));
        return string.Join(",", read.Find(names[0] + " ").Items.Select(i => i.Detail.Length > 0 ? $"{i.Label}={i.Detail}" : i.Label));
    }
    void Says(string what, string wants, string got) => Ok("help in a sentence: " + what, got == wants, got);
    Says(
        "a list",
        "chat,pf,on,off,toggle",
        Told("Open Kiln. Subcommands: /kiln chat, /kiln pf, /kiln on, /kiln off or /kiln toggle", "/kiln")
    );
    Says(
        "what each does",
        "on=covers your skin,off=takes it off,log=copies what is needed when something looks wrong",
        Told(
            "Opens the window. /kiln on covers your skin, and /kiln off takes it off. /kiln log copies what is needed when something looks wrong.",
            "/kiln"
        )
    );
    Says("also when it starts with one", "on,off,start,stop", Told("/kiln on, /kiln off, /kiln start|stop", "/kiln"));
    Says(
        "nothing that isn't an option",
        "",
        Told("Type /kiln to open it. /kiln opens the window, and /kiln will close it. Use /kiln for more. Not /kilns on.", "/kiln")
    );
    Says(
        "another name in brackets",
        "target=the small window,log=the log file",
        Told("Opens Kiln.\n/kiln target (or aim): the small window\n/kiln log: the log file", "/kiln")
    );
    IReadOnlyList<string> Lists(string kind) =>
        kind switch
        {
            "design" => ["Autumn", "Autumn Walk", "Ball Gown"],
            "collection" => ["Default", "Plain"],
            "mod" => ["Lace | Trim", "Long Hair"],
            "profile" => ["Tall"],
            _ => [],
        };
    foreach (
        var (typed, wants) in new[]
        {
            ("/glamour ap", "/glamour apply "),
            ("/glamour apply ", "/glamour apply Autumn"),
            ("/glamour apply bal", "/glamour apply Ball Gown"),
            ("/glamour apply walk", "/glamour apply Autumn Walk"),
            ("/glamour apply Autumn", "/glamour apply Autumn"),
            ("/glamour apply Autumn |", "/glamour apply Autumn | <me>"),
            ("/glamour apply Ball Gown", "/glamour apply Ball Gown"),
            ("/glamour apply Ball Gown ", "/glamour apply Ball Gown | <me>"),
            ("/penumbra collection ind", "/penumbra collection individual | "),
            ("/penumbra collection individual | pl", "/penumbra collection individual | Plain"),
            ("/penumbra mod enable Default | hair", "/penumbra mod enable Default | Long Hair"),
            ("/customize profile enable <me>,t", "/customize profile enable <me>,Tall"),
            ("/penumbra bulktag enable pl", "/penumbra bulktag enable Plain"),
            ("/penumbra bulktag enable Plain ", "/penumbra bulktag enable Plain | "),
            ("/glamour update ball", "/glamour update Ball Gown"),
            ("/glamourer q", "/glamourer qdb"),
            ("/customize profile disable <t>", "/customize profile disable <t>"),
            ("/heels te", "/heels temp"),
            ("/heels temp ", "/heels temp set "),
            ("/heels live", "/heels livepose"),
            ("/heels livepose ", "/heels livepose speed "),
            ("/heels livepose r", "/heels livepose reset all"),
            ("/heels emotesync d", "/heels emotesync delay "),
            ("/heels tog", "/heels toggle"),
            ("/honorific force c", "/honorific force clear"),
            ("/moodle remove self p", "/moodle remove self preset \""),
        }
    )
    {
        var known = new Completer(at, () => [], () => [], null, c => new CommandHelp(KnownCommands.Of(c, Lists)));
        var r = known.Find(typed, false);
        var got = r.Items.Count > 0 ? typed[..r.Start] + r.Items[0].Insert : "nothing";
        Ok("known: " + typed, got == wants, got);
    }
    Ok("Tab on nothing lists phrases", tab.Find("", true).Items.Count > 20);
    CommandEntry[] some = [new("/roll", "", false), new("/rollcall", "", false), new("/rolldice", "", false), new("/troll", "", true)];
    var starred = new Completer(
        at,
        () => some,
        () => [],
        favourite: (kind, what) =>
            (kind, what) is (SuggestKind.Command, "/rolldice") or (SuggestKind.Emote, "/troll") or (SuggestKind.Emoji, "smiley_cat")
    );
    string Named(string typed) => string.Join(" ", starred.Find(typed, false).Items.Select(i => i.Label));
    Ok("favourite commands come first", Named("/ro") == "/rolldice /roll /rollcall /troll", Named("/ro"));
    Ok("but after what is typed in full", Named("/roll") == "/roll /rolldice /rollcall /troll", Named("/roll"));
    Ok("favourite emoji too", starred.Find(":smi", false).Items[0] is { Detail: ":smiley_cat:", Kept: true });
    Ok("and nothing else says it is one", starred.Find(":smi", false).Items.Skip(1).All(i => !i.Kept));
}
else
    Console.WriteLine("Game files not found, so those checks were skipped. Set FFXIV_PATH to run them.");

var tmp = Path.Combine(Path.GetTempPath(), "murmur-test-" + Guid.NewGuid().ToString("N"));
Exception? bad = null;
ChatMessage Msg(string conv, string name, string text, bool mine = false) =>
    new()
    {
        Time = DateTime.Now,
        Type = XivChatType.Say,
        Conv = conv,
        Name = name,
        World = "W",
        Mine = mine,
        Body = Encoding.UTF8.GetBytes(text),
        Text = text,
    };
using (var h = new History(tmp, (e, _) => bad = e))
    for (var i = 0; i < 50; i++)
        h.Add("Wren Halloway@W", Msg(Convs.Near, "A B", "line " + i));
using (var h = new History(tmp, (e, _) => bad = e))
{
    var back = h.Load("Wren Halloway@W", 20);
    Ok(
        "newest 20 come back in order",
        back.Count == 20 && back[0].Text == "line 30" && back[^1].Text == "line 49" && back.All(b => b.Old),
        back.Count
    );
    File.AppendAllText(Directory.GetFiles(tmp, "*.jsonl", SearchOption.AllDirectories)[0], "{broken\n");
    Ok("a damaged line is skipped", h.Load("Wren Halloway@W", 999).Count == 50);
    Ok("other characters stay separate", h.Load("Someone Else@W", 10).Count == 0);
    var folder = Path.GetDirectoryName(Directory.GetFiles(tmp, "*.jsonl", SearchOption.AllDirectories)[0])!;
    string Row(DateTime at, string conv, XivChatType type, string name, string text, bool mine = false) =>
        System.Text.Json.JsonSerializer.Serialize(
            new
            {
                T = new DateTimeOffset(at).ToUnixTimeSeconds(),
                K = (int)type,
                C = conv,
                N = name,
                W = "W",
                M = mine,
                B = Convert.ToBase64String(Encoding.UTF8.GetBytes(text)),
                H = false,
            }
        );
    var (d1, d2) = (new DateTime(2026, 3, 1, 20, 0, 0), new DateTime(2026, 3, 2, 21, 5, 0));
    File.WriteAllLines(
        Path.Combine(folder, "2026-03-01.jsonl"),
        [
            Row(d1, Convs.Party, XivChatType.Party, "Juno Farrow", "tank here"),
            Row(d1, Convs.Party, XivChatType.Alliance, "Miri Ashdown", "left side"),
        ]
    );
    File.WriteAllLines(
        Path.Combine(folder, "2026-03-02.jsonl"),
        [
            Row(d2, Convs.Tell("Juno Farrow", "W"), XivChatType.TellIncoming, "Juno Farrow", "good run"),
            Row(d2, Convs.Tell("Juno Farrow", "W"), XivChatType.TellOutgoing, "Wren Halloway", "it was!", true),
            Row(d2, Convs.Near, XivChatType.Say, "Miri Ashdown", "Good evening"),
        ]
    );
    Ok("days, newest first", h.Days("Wren Halloway@W").Select(d => d.ToString("MMdd")).Skip(1).SequenceEqual(["0302", "0301"]));
    using var logs = new LogReader(h);
    LogReader.Result Find(Period? when, string words = "", string[]? from = null, LogReader.Person? who = null)
    {
        logs.Start(new LogReader.Query("Wren Halloway@W", when ?? default, words, (from ?? []).ToHashSet(), who));
        for (var i = 0; i < 2000; i++)
        {
            if (logs.Take() is { } r)
                return r;
            Thread.Sleep(2);
        }
        throw new TimeoutException();
    }
    string Got(LogReader.Result r) => string.Join("|", r.Messages.Select(m => m.Text));
    {
        var stars = new Stars(h, (e, _) => throw e);
        stars.Open("Wren Halloway@W");
        var kept = Find(Period.Day(d2)).Messages;
        stars.Set([kept[2], kept[0]], true);
        stars.Set([kept[0]], true);
        Ok("stars: each once", stars.Count == 2 && stars.Has(kept[0]) && !stars.Has(kept[1]), stars.Count);
        var again = new Stars(h, (e, _) => throw e);
        again.Open("Wren Halloway@W");
        Ok("stars: still there the next time", again.Count == 2 && again.Has(kept[2]));
        LogReader.Result Starred(string words = "")
        {
            logs.Start(new LogReader.Query("Wren Halloway@W", default, words, new HashSet<string>(), null) { Starred = true });
            for (var i = 0; i < 2000; i++)
                if (logs.Take() is { } r)
                    return r;
                else
                    Thread.Sleep(2);
            throw new TimeoutException();
        }
        Ok(
            "stars: the logs can show only those",
            Got(Starred()).Split('|').Order().SequenceEqual(["Good evening", "good run"]),
            Got(Starred())
        );
        Ok("stars: and look through them", Got(Starred("evening")) == "Good evening", Got(Starred("evening")));
        Ok("stars: with who is in them", Starred().People.Count > 0 && Starred().Channels.Count > 0);
        Ok("stars: not taken for a day", h.Days("Wren Halloway@W").Count == 3, h.Days("Wren Halloway@W").Count);
        stars.Set(kept, false);
        Ok("stars: can be taken off", stars.Count == 0 && Starred().Messages.Count == 0);
        stars.Open("");
        stars.Set(kept, true);
        Ok("stars: not without a character", stars.Count == 0);
    }
    RightToLeftTests.Run(Ok);
    CatTests.Run(Ok);
    PetCatTests.Run(Ok);
    CommonLettersTests.Run((name, good, got) => Ok(name, good, got));
    WebTests.Run(Ok);
    var due = new Reminder { At = new(2026, 3, 1, 12, 0, 0) };
    Ok("reminder: at its time", !due.IsDue(new(2026, 3, 1, 11, 59, 0), false) && due.IsDue(new(2026, 3, 1, 12, 0, 0), true));
    Ok("reminder: or after the duty", !new Reminder().IsDue(DateTime.Now, true) && new Reminder().IsDue(DateTime.Now, false));
    Ok("one day", Got(Find(Period.Day(d2))) == "good run|it was!|Good evening", Got(Find(Period.Day(d2))));
    Ok(
        "all days, oldest first",
        Find(null) is { More: false } every && every.Messages.Count == 55 && every.Messages[0].Text == "tank here"
    );
    Ok("several days", Got(Find(new Period(d1.Date, new(2026, 3, 3)))) == "tank here|left side|good run|it was!|Good evening");
    Ok("from a day on", Find(new Period(d2.Date, null)).Messages.Count == 53);
    Ok("up to a day", Got(Find(new Period(null, d2.Date))) == "tank here|left side");
    Ok(
        "from a time on, with only who was there then",
        Find(new Period(d2.AddSeconds(1), d2.Date.AddDays(1))) is { Messages.Count: 0, People.Count: 0, Channels.Count: 0 }
            && Find(new Period(d2, d2.AddSeconds(1))).Messages.Count > 0
    );
    Ok("words on all days, any case", Got(Find(null, "GOOD")) == "good run|Good evening");
    Ok(
        "a channel",
        Got(Find(null, "", [Sources.Alliance])) == "left side"
            && Got(Find(null, "", [Sources.Alliance, Convs.Party])) == "tank here|left side"
    );
    Ok("a player, with my side of the tells", Got(Find(null, "", null, new("Juno Farrow", "W"))) == "tank here|good run|it was!");
    Ok("only me", Got(Find(null, "", null, new("", "", true))) == "it was!");
    Ok("filters together", Got(Find(null, "good", [Sources.Tells], new("Juno Farrow", "W"))) == "good run");
    Ok(
        "choices come from what is there",
        Find(Period.Day(d1)) is { } first
            && first.Channels.SequenceEqual([Convs.Party, Sources.Alliance])
            && first.People.Select(p => p.Name).SequenceEqual(["Juno Farrow", "Miri Ashdown"])
    );
    Ok("a missing day is empty", Find(Period.Day(new(2020, 1, 1))).Messages.Count == 0);
    bad = null; // that one was meant to fail
    var writing = Task.Run(() =>
    {
        for (var i = 0; i < 150; i++)
        {
            h.Add("Wren Halloway@W", Msg(Convs.Near, "A B", "busy " + i));
            Thread.Sleep(1);
        }
    });
    while (!writing.IsCompleted)
        Find(null);
    for (var i = 0; i < 100 && Find(null, "busy ").Messages.Count < 150; i++)
        Thread.Sleep(20);
    Ok("nothing lost while reading", Find(null, "busy ").Messages.Count == 150 && bad is null, bad);
    Ok(
        "as a line of text",
        LogReader.AsText(Find(Period.Day(d2)).Messages[1], "Tells").StartsWith("[2026-03-02 21:05] [Tells] to ")
            && LogReader.AsText(Find(Period.Day(d1)).Messages[0], "Party") == "[2026-03-01 20:00] [Party] Juno Farrow@W: tank here",
        LogReader.AsText(Find(Period.Day(d2)).Messages[1], "Tells")
    );
    static string Called(string name, string world) => name == "Juno Farrow" ? "Bee" : "";
    Ok(
        "as text with nicknames",
        LogReader.AsText(Find(Period.Day(d1)).Messages[0], "Party", Called) == "[2026-03-01 20:00] [Party] Bee (Juno Farrow@W): tank here"
            && LogReader
                .AsText(
                    new ChatMessage
                    {
                        Time = d1,
                        Body = [],
                        Mine = true,
                        Name = "Wren Halloway",
                        Conv = Convs.Tell("Juno Farrow", "W"),
                        Text = "hello",
                        Type = XivChatType.TellOutgoing,
                    },
                    "Tells",
                    Called
                )
                .EndsWith("[Tells] to Bee (Juno Farrow@W), Wren Halloway: hello"),
        LogReader.AsText(Find(Period.Day(d1)).Messages[0], "Party", Called)
    );
    var copy = h.WriteText(["one", "two"]);
    Ok("the text copy is written", File.ReadAllLines(copy).SequenceEqual(["one", "two"]));
    h.DeleteAll();
    Ok("and deleted with the rest", !File.Exists(copy));
    Ok("delete works", h.Load("Wren Halloway@W", 10).Count == 0);
}
Ok("no history errors", bad is null, bad);
Directory.Delete(tmp, true);

var st = new MessageStore();
var tell = Convs.Tell("Miri Ashdown", "Gilgamesh");
st.Add(Msg(tell, "Miri Ashdown", "hi"));
st.Add(Msg(tell, "Wren Halloway", "yo", true));
st.Add(Msg(Convs.Near, "Juno Farrow", "x"));
Ok("/r answers the last person to write, not me", st.LastTeller == ("Miri Ashdown", "W"), st.LastTeller);
Ok("home leaves tells out", st.Get(Convs.Home).Count == 1);
Ok("people list", st.People[0].Name == "Juno Farrow" && st.People.All(p => p.Name != "Wren Halloway"));

{
    ChatMessage Put(string conv, string name = "Juno Farrow", bool mine = false, string text = "x") =>
        new()
        {
            Time = new DateTime(2026, 1, 1),
            Type = Convs.IsEvents(conv) ? XivChatType.Debug : XivChatType.Say,
            Conv = conv,
            Name = name,
            World = "Kujata",
            Mine = mine,
            Body = [],
            Text = text,
        };
    var juno = Convs.Tell("Juno Farrow", "Kujata");
    var start = new DateTime(2026, 1, 1, 12, 0, 0);

    var u = new Unnoticed();
    u.Add(Put(Convs.Company), start, true);
    u.Add(Put(Convs.Company, "Hale Winter"), start);
    Ok("unnoticed: a favourite stays one after others", u.Starred(Convs.Company) && u.Count(Convs.Company) == 2);
    u.Add(Put(Convs.Company, mine: true), start);
    Ok("unnoticed: until you answer", !u.Starred(Convs.Company) && !u.Stars.Any());

    var f = new Favourites([], new Alts([new AltGroup { Who = ["Juno Farrow@Kujata", "Second Farrow@Kujata"] }]));
    f.Set("Second Farrow", "Kujata", true);
    Ok("favourites: all of their characters", f.Has("Juno Farrow", "Kujata") && !f.Has("Juno Farrow", "Gilgamesh"));
    f.Set("Juno Farrow", "Kujata", false);
    Ok("favourites: removed by any of them", f.All.Count == 0);

    var c = new CatchUp();
    c.Add(Put(juno), start);
    c.Add(Put(juno), start.AddMinutes(10));
    c.Update(true, () => start.AddMinutes(5));
    c.Add(Put(Convs.Company, "Hale Winter"), start.AddMinutes(90));
    c.Add(Put(juno), start.AddMinutes(95));
    Ok("catch-up: nothing yet", c.Rows.Count == 0);
    c.Update(false, () => start);
    Ok("catch-up: tells first and together", c.Rows is [{ Count: 2 }, { Last.Name: "Hale Winter" }], c.Rows.Count);
    c.Answered(juno);
    Ok("catch-up: not what you answered", c.Rows.Count == 1);

    Dock One(string id, bool tells, params string[] tabs) =>
        new()
        {
            Id = id,
            Tells = tells,
            Root = new DockPart { Tabs = [.. tabs], Open = tabs[^1] },
        };
    var other = Convs.Tell("Hale Winter", "Kujata");
    List<string> popouts = [Convs.Party, juno, "tab:9"];
    List<Dock> docks = [One("party", false, Convs.Party, "tab:9"), One("tells", true, juno)];
    var saved = SavedLayout.Of("x", popouts, docks);
    Ok("layout: no names of people in it", !saved.Popouts.Concat(saved.Docks.SelectMany(d => d.Tabs())).Any(Convs.IsTell));
    popouts = [other, Convs.Company];
    docks = [One(Convs.Company, false, Convs.Company, other)];
    saved.Use(popouts, docks, id => id != "tab:9");
    Docks.Sync(docks, popouts);
    Ok(
        "layout: tells of now go where tells were",
        popouts.SequenceEqual([Convs.Party, other]) && docks.Find(d => d.Tells) is { } shared && shared.Tabs().SequenceEqual([other]),
        string.Join(",", popouts)
    );
    Ok("layout: without a deleted tab", docks.Count == 2 && docks[0].Tabs().SequenceEqual([Convs.Party]));
    saved = SavedLayout.Of("y", [Convs.Party], [One("party", false, Convs.Party)]);
    saved.Use(popouts, docks, _ => true);
    Docks.Sync(docks, popouts);
    Ok("layout: tells keep their window when it has none", docks.Exists(d => d.Tabs().SequenceEqual([other])) && docks.Count == 2);

    Ok(
        "kinds: a plugin next to the rest",
        Kind.Switch(["say", "alerts"], "plugin:Quill", true) is ["say", "alerts", "plugin:Quill"]
            && Kind.Switch(["say", "plugin:Quill", "plugin:Other"], "plugin:Quill", false) is ["say", "plugin:Other"]
            && Kind.Switch(["plugin:Quill", "alerts"], "alerts", false) is ["plugin:Quill"]
    );
    var s = new MessageStore { NamesOf = id => [id, "Quill & Work"] };
    s.SetHome(["alerts"]);
    s.Add(Put(Convs.Alerts, "", text: "[quill work] one"));
    s.Add(Put(Convs.Alerts, "", text: "[Other] two"));
    s.SetTabs([new CustomTab { Id = "tab:1", From = ["plugin:Quill"] }]);
    s.Add(Put(Convs.Alerts, "", text: "[Quill] three"));
    Ok("own tab: has what the plugin wrote", s.Get("tab:1").Count == 2 && s.Get(Convs.Alerts).Count == 1 && s.Get(Convs.Home).Count == 1);
    s.SetTabs([]);
    Ok("own tab: all back without it", s.Get(Convs.Alerts).Count == 3 && s.Get(Convs.Home).Count == 3, s.Get(Convs.Alerts).Count);
}

var pics = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Murmur/Emoji"));
using (var raster = new EmojiRaster())
{
    const int px = 20;
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var bad2 = new List<string>();
    var rows = (Emoji.All.Count + 49) / 50;
    var sheet = new byte[50 * px * 4 * px * rows];
    for (var i = 0; i < Emoji.All.Count; i++)
    {
        var p = raster.Load(Path.Combine(pics, Emoji.All[i].File + ".png"), px);
        var solid = 0;
        for (var k = 3; k < p.Length; k += 4)
            if (p[k] > 100)
                solid++;
        if (solid < 12)
            bad2.Add(Emoji.All[i].Name);
        for (var y = 0; y < px; y++)
            Array.Copy(p, y * px * 4, sheet, ((i / 50 * px + y) * 50 * px + i % 50 * px) * 4, px * 4);
    }
    Console.WriteLine($"scaled {Emoji.All.Count} emoji pictures, {sw.Elapsed.TotalMilliseconds / Emoji.All.Count:0.00} ms each");
    Ok("none blank", bad2.Count == 0, string.Join(' ', bad2));
    if (args.Length > 0)
        WriteBmp(args[0], 50 * px, sheet);
}

{
    string? World(string w) =>
        new[] { "Gilgamesh", "Phoenix", "Balmung" }.FirstOrDefault(x => x.Equals(w, StringComparison.OrdinalIgnoreCase));
    string One(string t) =>
        string.Join(
            "; ",
            Places
                .Find(t, t, World)
                .Select(f => $"[{t.Substring(f.At, f.Length)}] {(f.Place.World.Length > 0 ? f.Place.World + " " : "")}{f.Place.Label}")
        );
    void Is(string t, string want)
    {
        var got = One(t);
        Ok($"place: {t}", got == want, got);
    }
    Is("Come by! Mist W12 P30 tonight", "[Mist W12 P30] Mist, Ward 12, Plot 30");
    Is("Balmung | Goblet | Ward 5 | Plot 41", "[Balmung | Goblet | Ward 5 | Plot 41] Balmung Goblet, Ward 5, Plot 41");
    Is("w5p12 lavender beds on Phoenix", "[w5p12 lavender beds] Phoenix Lavender Beds, Ward 5, Plot 12");
    Is("Shirogane, Ward 3, Plot 8", "[Shirogane, Ward 3, Plot 8] Shirogane, Ward 3, Plot 8");
    Is("Plot 60, Ward 30, Empyreum", "[Plot 60, Ward 30, Empyreum] Empyreum, Ward 30, Plot 60");
    Is("the Mist, W2 sub Apt 14", "[the Mist, W2 sub Apt 14] Mist, Ward 2, Apartment 14 (subdivision)");
    Is("LB w10 a7", "[LB w10 a7] Lavender Beds, Ward 10, Apartment 7");
    Is("it's at ward 4 plot 9", "[ward 4 plot 9] Ward 4, Plot 9");
    Is("Mist W31 P5 and W5 P61", "");
    Is("we won 5 plots", "");
    Is("I need 12 more, pls w8 4 me", "");
    Is("hunt at (12.3, 8.1) now", "[(12.3, 8.1)] X 12.3, Y 8.1");
    Is("x: 21.4 y: 6.0 for the chest", "[x: 21.4 y: 6.0] X 21.4, Y 6.0");
    Is("X:10, Y:20", "[X:10, Y:20] X 10.0, Y 20.0");
    Is("(99.1, 8.1) or 3.5, 4.5 or x2", "");
    Is("Mist w1 p1 or Goblet w2 p2", "[Mist w1 p1] Mist, Ward 1, Plot 1; [Goblet w2 p2] Goblet, Ward 2, Plot 2");
    var split = Places.Find(" W12 P30", "Mist W12 P30", World);
    Ok("a district in auto-translate still counts", split is [{ Place.District: "Mist" }]);
}

{
    string Rp(params string[] pieces)
    {
        var st = new RpText.State();
        return string.Concat(
            pieces
                .SelectMany(p => RpText.Split(p, st))
                .Select(p => p.Kind == RpText.Kind.None ? p.Text : $"<{p.Kind.ToString()[0]}:{p.Text}>")
        );
    }
    void Is(string t, string want)
    {
        var got = Rp(t);
        Ok($"rp: {t}", got == want, got);
    }
    Is("She nods. \"Fine,\" she says.", "She nods. <S:\"Fine,\"> she says.");
    Is("*waves* hello ((brb phone))", "<A:*waves*> hello <O:((brb phone))>");
    Is("“Curly too” ok", "<S:“Curly too”> ok");
    Is("\"This goes on in the next post", "<S:\"This goes on in the next post>");
    Is("a 6\" ruler and 5*3*2", "a 6\" ruler and 5*3*2");
    Is("lonely * star", "lonely * star");
    Is("((left open", "<O:((left open>");
    Is("nothing here", "nothing here");
    Ok(
        "a quote carries on past a phrase",
        Rp("say \"one ", "two\" done") == "say <S:\"one ><S:two\"> done",
        Rp("say \"one ", "two\" done")
    );
    var made = new Lumina.Text.SeStringBuilder();
    var spots = new List<Place>();
    MessageText.AppendBody(
        made,
        "\"Meet at Mist W1 P2\" *grins*"u8,
        ["grins"],
        new MessageText.Style(1, 2, new(3, 4, 5), (a, b) => Places.Find(a, b, _ => null)),
        [],
        spots
    );
    Ok(
        "styles and places leave the words as they were",
        MessageText.Plain(made.ToArray()) == "\"Meet at Mist W1 P2\" *grins*" && spots is [{ Ward: 1, Plot: 2 }],
        MessageText.Plain(made.ToArray())
    );
}

{
    static float Wide(string t) => t.Length;
    var raw = "one two three four five";
    Ok("wraps on spaces, same length", SoftWrap.Flow(raw, 9, Wide) == "one two\nthree\nfour five", SoftWrap.Flow(raw, 9, Wide));
    Ok("a long word stays whole", SoftWrap.Flow("aaaaaaaaaaaaaaaa b", 9, Wide) == "aaaaaaaaaaaaaaaa\nb");
    Ok("typing keeps wraps as spaces", SoftWrap.Read("one twoo\nthree", "one two\nthree", 8) == ("one twoo three", 8));
    var (r, c) = SoftWrap.Read("one\ntwo\nthree", "one two\nthree", 4);
    Ok("Enter makes a real break", r == "one¶ two three" && c == 5, r + c);
    var shown = SoftWrap.Flow("one¶ two", 50, Wide);
    Ok("shown on its own line", shown == "one¶\ntwo");
    Ok("Backspace joins them again", SoftWrap.Read("one¶two", shown, 4) == ("onetwo", 3), SoftWrap.Read("one¶two", shown, 4));
    Ok("pasting lines keeps them apart", SoftWrap.Read("a\nb\nc", "", 5).Raw == "a¶ b¶ c");
    Ok("each part is its own message", Splitter.Split("one¶ two¶ ¶ three", 490, bytes).SequenceEqual(new[] { "one", "two", "three" }));
    Ok(
        "long parts are split further",
        Splitter.Split("short¶ " + post, 490, bytes) is { Count: > 2 } many && many[0] == "short" && many.All(m => bytes(m) <= 480)
    );
}

{
    var k = new Mask { On = true };
    k.Learn("Hale Winter", true);
    k.Learn("Juno Farrow", true);
    k.Learn("Rose D'an-Moss", false);
    string Bars(string x) => string.Concat(x.Select(c => k.IsBar(c) ? $"[{k.Who(c)}]" : c.ToString()));
    void Is(string t, Mask.Kind kind, string want)
    {
        var got = Bars(k.Text(t, kind));
        Ok($"hidden: {t}", got == want, got);
    }
    Is("Hale Winter casts Cure.", Mask.Kind.Event, "[Hale Winter] casts Cure.");
    Is("thanks Hale, and juno farrow's too", Mask.Kind.Talk, "thanks [Hale Winter], and [Juno Farrow]'s too");
    Is("Winter's here. Ask Farrow.", Mask.Kind.Talk, "[Hale Winter]'s here. Ask [Juno Farrow].");
    Is("H. Winter hits Juno F. for 10. J. F. falls.", Mask.Kind.Event, "[Hale Winter] hits [Juno Farrow] for 10. [Juno Farrow] falls.");
    Is("Winter is coming", Mask.Kind.Event, "Winter is coming");
    Is("a Rose for Rose D'an-Moss.", Mask.Kind.Talk, "a Rose for [Rose D'an-Moss].");
    Is("Hale Winter@Gilgamesh, Haley Winters", Mask.Kind.Talk, "[Hale Winter], Haley Winters");
    Is("Zed Unknown hugs Ivy Stranger.", Mask.Kind.Emote, "[Zed Unknown] hugs [Ivy Stranger].");
    Is("Zed Other pats Ivy Other's head.", Mask.Kind.Emote, "[Zed Other] pats [Ivy Other]'s head.");
    Ok("one bar a person", k.Name("Hale Winter") == k.Name("Hale W.") && k.Name("Hale Winter") != k.Name("Juno Farrow"));
    Ok("as plain text", k.Plain("a " + k.Name("Hale Winter")) == "a █████");
    string Cover(SeStringBuilder b, Mask.Kind kind) => Bars(new ReadOnlySeString(MessageText.Hide(b.ToArray(), k, kind)).ToMacroString());
    var far = Cover(
        new SeStringBuilder().Append("Hale Winter").AppendIcon(88).Append("Sophia cheers Ada Marsh").AppendIcon(88).Append("Kujata up."),
        Mask.Kind.Event
    );
    Ok("worlds go with the names, known or not", far == "[Hale Winter] cheers [Ada Marsh] up.", far);
    var linked = Cover(
        new SeStringBuilder().PushLinkCharacter("Cleo Finch", 63).Append("Cleo Finch").PopLink().AppendIcon(88).Append("Odin has joined."),
        Mask.Kind.Event
    );
    Ok("a linked player", linked.Contains("[Cleo Finch]") && !linked.Contains("Odin") && linked.EndsWith(" has joined."), linked);
    k.On = false;
    Ok("off changes nothing", k.Name("Hale Winter") == "Hale Winter" && k.Text("Hale Winter", Mask.Kind.Talk) == "Hale Winter");
}

{
    string Fold(string by, params string[] t)
    {
        var g = EmoteGroup.Of(by, t[0], t[1]);
        foreach (var x in t.Skip(2))
            if (g is null || !g.Add(x))
                return "no";
        return g is null ? "no" : g.Text(false);
    }
    void Is(string want, string by, params string[] t)
    {
        var got = Fold(by, t);
        Ok($"emotes: {want}", got == want, got);
    }
    const string H = "Hale Winter";
    Is(
        "Hale Winter tries to cheer Ann Bell and Bob Cole up.",
        H,
        "Hale Winter tries to cheer Ann Bell up.",
        "Hale Winter tries to cheer Bob Cole up."
    );
    Is(
        "Hale Winter tries to cheer you, Sol Reed@Sophia and 3 others up.",
        H,
        "Hale Winter tries to cheer Sol Reed@Sophia up.",
        "Hale Winter tries to cheer D'an Moss up.",
        "Hale Winter tries to cheer you up.",
        "Hale Winter tries to cheer Nai Fen@Cactuar up.",
        "Hale Winter tries to cheer Mia Holt up."
    );
    Is(
        "Hale Winter waves to Ann Bell, Bob Cole and Mia Holt.",
        H,
        "Hale Winter waves to Ann Bell.",
        "Hale Winter waves to Bob Cole.",
        "Hale Winter waves to Mia Holt."
    );
    Is("Hale Winter pats Ann Bell and D'an Moss's head.", H, "Hale Winter pats Ann Bell's head.", "Hale Winter pats D'an Moss's head.");
    Is("You wave to Ann Bell and Bob Bell.", "Wren Halloway", "You wave to Ann Bell.", "You wave to Bob Bell.");
    Is("You wave to Ann Bell and Ann Cole.", "Wren Halloway", "You wave to Ann Bell.", "You wave to Ann Cole.");
    Is(
        "Hale Winter@Odin waves to Ann Bell and you.".Replace("Ann Bell and you", "you and Ann Bell"),
        H,
        "Hale Winter@Odin waves to Ann Bell.",
        "Hale Winter@Odin waves to you."
    );
    Is("no", H, "Hale Winter waves.", "Hale Winter dances.");
    Is("no", H, "Hale Winter waves to Ann Bell.", "Hale Winter bows to Ann Bell.");
    Is("no", H, "Hale Winter waves.", "Hale Winter waves to Ann Bell.");
    Is("no", H, "Hale Winter looks around happily.", "Hale Winter looks around sadly.");
    var again = EmoteGroup.Of(H, "Hale Winter waves to Ann Bell.", "Hale Winter waves to Bob Cole.")!;
    Ok("the same person twice is one name", again.Add("Hale Winter waves to Ann Bell.") && again.Targets.Count == 2 && again.Count == 3);
    Ok(
        "another emote is left alone",
        !again.Add("Hale Winter bows to Ann Bell.") && again.Text() == "Hale Winter waves to Ann Bell and Bob Cole."
    );
}

{
    var j = new JobNames();
    j.Set([
        ("Hale Winter", "Gilgamesh", 24),
        ("Hale Winters", "Gilgamesh", 41),
        ("Juno Farrow", "Phoenix", 19),
        ("Jude Frost", "Phoenix", 21),
        ("Nobody Yet", "Phoenix", 0),
    ]);
    string Line(string t) =>
        j.In(t) is { } who ? new ReadOnlySeString(MessageText.AddJobs(Encoding.UTF8.GetBytes(t), who)).ToMacroString() : t;
    void Is(string t, string want)
    {
        var got = Line(t);
        Ok($"jobs: {t}", got == want, got);
    }
    Is("Hale Winter casts Cure.", "<icon(151)> Hale Winter casts Cure.");
    Is("Hale Winters hits Juno Farrow for 10.", "<icon(170)> Hale Winters hits <icon(146)> Juno Farrow for 10.");
    Is("Juno F. uses Shield Lob on H. Winter.", "<icon(146)> Juno F. uses Shield Lob on <icon(151)> H. Winter.");
    Is("J. F. attacks.", "J. F. attacks.");
    Is("The striking dummy takes 5 damage.", "The striking dummy takes 5 damage.");
    Is("McHale Winter waves.", "McHale Winter waves.");
    Ok("someone's job by name and world", j.Of("Juno Farrow", "Phoenix") == 19 && j.Of("Juno Farrow", "Gilgamesh") == 0);
    var linked = new SeStringBuilder()
        .PushLinkCharacter("Hale Winter", 63)
        .Append("Hale Winter")
        .PopLink()
        .Append(" casts Cure.")
        .ToArray();
    Ok(
        "also inside a link, words unchanged",
        MessageText.Plain(MessageText.AddJobs(linked, j.In("Hale Winter casts Cure.")!)) == " Hale Winter casts Cure."
    );
}

{
    var u = new UndoLog();
    var clock = new DateTime(2026, 1, 1);
    foreach (var t in new[] { "h", "hi", "hi ", "hi y", "hi yo" })
        u.Note(t, t.Length, clock = clock.AddMilliseconds(100));
    Ok("undo goes back a word", u.Step(-1)?.Text == "hi" && u.Step(-1)?.Text == "" && u.Step(-1) is null);
    Ok("and forward", u.Step(1)?.Text == "hi" && u.Step(1)?.Text == "hi yo" && u.Step(1) is null);
    u.Step(-1);
    u.Note("hi there", 8, clock);
    Ok("typing after undo drops what was undone", u.Step(1) is null && u.Step(-1)?.Text == "hi");
    u.Clear("rest");
    Ok("a sent message can't come back", u.Step(-1) is null);
    Ok("pasted lines can become spaces", SoftWrap.Read("a\nb", "", 3, false) == ("a b", 3));
}

{
    var s2 = new MessageStore();
    var at = new DateTime(2026, 1, 1);
    void Put(XivChatType type, string text, string conv = "") =>
        s2.Add(
            new ChatMessage
            {
                Time = at = at.AddSeconds(1),
                Type = type,
                Conv = conv.Length > 0 ? conv : Convs.For(type),
                Name = "Near One",
                World = "Gilgamesh",
                Body = [],
                Text = text,
            }
        );
    string Read(string id) => string.Join(",", s2.Get(id).Select(m => m.Text));
    Put(XivChatType.Say, "say1");
    Put(XivChatType.FreeCompany, "fc1");
    Put(XivChatType.Shout, "shout1");
    Put(XivChatType.TellIncoming, "tell1", Convs.Tell("Near One", "Gilgamesh"));
    var one = CustomTab.New([]);
    one.From = [Sources.Shout, Convs.Company, Sources.Tells];
    var two = CustomTab.New([one]);
    two.From = [Sources.Say];
    s2.SetTabs([one, two]);
    Ok("new tabs get their own id", one.Id == "tab:1" && two.Id == "tab:2" && CustomTab.New([two]).Id == "tab:1");
    Ok("a new tab fills with what is loaded, in order", Read(one.Id) == "fc1,shout1,tell1", Read(one.Id));
    var v = s2.Version(one.Id);
    Put(XivChatType.Yell, "yell1");
    Put(XivChatType.FreeCompany, "fc2");
    Put(XivChatType.StandardEmote, "emote1");
    Ok(
        "then only takes its own channels",
        Read(one.Id) == "fc1,shout1,tell1,fc2" && Read(two.Id) == "say1" && s2.Version(one.Id) == v + 1,
        Read(one.Id)
    );
    foreach (var m in new[] { s2.Get(Convs.Near)[0], s2.Get(Convs.Near)[1], s2.Get(Convs.Company)[0] })
        s2.MarkUnread(m);
    Ok("unread counts per tab", s2.Unread(one.Id) == 2 && s2.Unread(two.Id) == 1 && s2.Unread(Convs.Near) == 2, s2.Unread(one.Id));
    s2.MarkRead(Convs.Company);
    Ok("reading the channel clears it here too", s2.Unread(one.Id) == 1);
    s2.MarkRead(one.Id);
    Ok("reading the tab leaves other channels alone", s2.Unread(one.Id) == 0 && s2.Unread(Convs.Near) == 1);
    Ok("typing goes to the first channel that can be typed in", one.Target == new Target(Chan.Shout), one.Target);
    one.Reply = Convs.Company;
    Ok("or the one picked", one.Target == new Target(Chan.FreeCompany));
    one.From.Remove(Convs.Company);
    Ok("not one it no longer has", one.Target == new Target(Chan.Shout));
    Ok("nowhere to type", new CustomTab { From = [Sources.Tells, Convs.Alerts] }.Target is null);
    Ok(
        "every message type belongs to a known channel",
        Enum.GetValues<XivChatType>().All(t => Convs.For(t) == "" || Sources.All.Contains(Sources.Of(Convs.For(t), t)))
    );
    s2.Clear();
    Ok("a new character starts empty", s2.Get(one.Id).Count == 0);
    Put(XivChatType.Shout, "after");
    Ok("and keeps filling", Read(one.Id) == "after");
}

{
    var (loot, prog, dig) = (XivChatType.LootNotice, XivChatType.Progress, XivChatType.Gathering);
    void Is(string what, Loot? got, Loot? want) => Ok("loot: " + what, got == want, got);
    Is("one item", Loot.Read(loot, "You obtain an iron ore.", 5111), new Loot(1, 0, 0));
    Is("several", Loot.Read(loot, "You obtain 1,203 iron ores.", 5111), new Loot(1203, 0, 0));
    Is("with a bonus", Loot.Read(loot, "You obtain 3(+20%) iron ores.", 5111), new Loot(3, 0, 0));
    Is("gil", Loot.Read(loot, "You obtain 12,345 gil.", 0), new Loot(0, 12345, 0));
    Is(
        "tomestones by name",
        Loot.Read(loot, "You obtain 40 Allagan tomestones of poetics.", 28),
        new Loot(0, 0, 0, "Allagan tomestones of poetics", 40)
    );
    Is(
        "both in one",
        Loot.Read(loot, "A bonus of 5,000 experience points and 1,200 gil has been awarded for using the duty roulette.", 0),
        new Loot(0, 1200, 5000)
    );
    Is("EXP", Loot.Read(prog, "You gain 12,000 (+50%) experience points.", 0), new Loot(0, 0, 12000));
    Is("EXP for a job", Loot.Read(prog, "You gain 900 Paladin experience points.", 0), new Loot(0, 0, 900));
    Is("someone else's", Loot.Read(loot, "Juno Farrow obtains a rare minion.", 5111), null);
    Is("other people's EXP", Loot.Read(prog, "Juno Farrow gains 900 experience points.", 0), null);
    Is("other kinds of EXP", Loot.Read(prog, "You gain 300 elemental experience points.", 0), null);
    Is("losing it", Loot.Read(prog, "You lose 300 experience points.", 0), null);
    Is("a level", Loot.Read(prog, "You attain level 50!", 0), null);
    Is("no gil", Loot.Read(loot, "Unable to obtain gil.", 0), null);
    Is("another kind of line", Loot.Read(XivChatType.SystemMessage, "You obtain 500 gil.", 0), null);
    Is("German items", Loot.Read(loot, "Du hast 1.203 Eisenerze erhalten.", 5111), new Loot(1203, 0, 0));
    Is("German gil", Loot.Read(loot, "Du hast 12.345 Gil erhalten.", 0), new Loot(0, 12345, 0));
    Is("German EXP", Loot.Read(prog, "Deine Routine als Paladin steigt um 12.000\u00A0(+50\u00A0%).", 0), new Loot(0, 0, 12000));
    Is("French items", Loot.Read(loot, "Vous obtenez 3 minerais de fer.", 5111), new Loot(3, 0, 0));
    Is("French gil", Loot.Read(loot, "Vous obtenez 12\u00A0345 gils.", 0), new Loot(0, 12345, 0));
    Is("Japanese items", Loot.Read(loot, "アイアンオア×3を手に入れた。", 5111), new Loot(3, 0, 0));
    Is("Japanese gil", Loot.Read(loot, "12,345ギルを手に入れた。", 0), new Loot(0, 12345, 0));
    Is("someone else's in Japanese", Loot.Read(loot, "Juno Farrowは、アイアンオアを手に入れた。", 5111), null);
    Is("gathering in German", Loot.Read(dig, "3 Eisenerze", 5111), new Loot(3, 0, 0));
    var h = new Haul();
    h.Add(new Loot(0, 0, 900));
    h.Add(new Loot(0, 0, 1100));
    Ok("only EXP is gained", h.Text() == "Gained 2,000 EXP", h.Text());
    h.Add(new Loot(1, 0, 0));
    h.Add(new Loot(0, 1500, 0));
    h.Add(new Loot(0, 0, 0, "tomestones", 40));
    h.Add(new Loot(0, 0, 0, "tomestones", 20));
    Ok("the rest in order", h.Text() == "Obtained 1 item · 1,500 gil · 60 tomestones · 2,000 EXP", h.Text());
}

{
    PartyChange.Member A = new("Hale Winter", "Kujata", 19),
        B = new("Juno Farrow", "Kujata", 24),
        C = new("Miri Ashdown", "Gilgamesh", 42);
    var p = new PartyChange();
    string See(params PartyChange.Member[]? now) =>
        string.Join("|", p.Look(now).Select(l => l.Before + string.Join(",", l.Who.Select(m => m.Name[..4])) + l.After));
    Ok("party: the first look says nothing", See(A) == "" && See(A) == "");
    Ok("party: a change has to last", See(A, B) == "" && See(A, B) == "Juno joined the party" && See(A, B) == "");
    See(A, B, C);
    See(A);
    Ok("party: a flicker is ignored", See(A, B) == "" && See(A, B) == "");
    See(A, C);
    Ok("party: swapped", See(A, C) == "Juno left the party|Miri joined the party");
    See(null);
    See(null);
    See(A, C);
    Ok("party: loading is not leaving", See(A, C) == "");
    See(A with { Job = 21 }, C);
    Ok("party: nor is another job", See(A with { Job = 21 }, C) == "");
    See();
    Ok("party: over", See() == "You're no longer in a party");
    See(A, B);
    Ok("party: joined one", See(A, B) == "You're in a party with Hale,Juno");
}

{
    var s3 = new MessageStore();
    ChatMessage New(string conv, string text)
    {
        var m = new ChatMessage
        {
            Time = new DateTime(2026, 1, 1),
            Type = XivChatType.Say,
            Conv = conv,
            Name = "Near One",
            World = "Kujata",
            Body = [],
            Text = text,
        };
        s3.Add(m);
        s3.MarkUnread(m);
        return m;
    }
    Ok("nothing unread, nothing new", s3.MarkRead(Convs.Near) is null);
    var a1 = New(Convs.Company, "1");
    var a2 = New(Convs.Near, "2");
    New(Convs.Company, "3");
    Ok("the first unread one comes back", s3.MarkRead(Convs.Near) == a2);
    New(Convs.Near, "4");
    Ok("over several channels the earliest", s3.MarkRead([Convs.Near, Convs.Company]) == a1);
    Ok("only once", s3.MarkRead(Convs.Company) is null);
}

{
    void Is(string text, string want)
    {
        var got = string.Join(",", SpellText.Words(text).Select(w => w.Text));
        Ok("spelling: " + text, got == want, got);
    }
    Is("did you see that", "did,you,see,that");
    Is("I don't think so", "don't,think,so");
    Is("lol brb gonna glam", "");
    Is("soooo good hahaha", "good");
    Is("meet Hale at the inn. Tehre he is", "meet,at,the,inn,Tehre,he,is");
    Is("WTB LFG STATIC now", "now");
    Is("w-what are you do- hey", "what,are,you,hey");
    Is("just walkin' by", "just,by");
    Is("see https://example.com/thing or www.thing.net/x ok", "see,or,ok");
    Is("«Nice to meet you.» hi :smile_cat: <flag> yes", "hi,yes");
    Is("ask Juno Farrow@Kujata about p8s and 3pm", "ask,about,and");
    Is("/echo wrogn", "");
    Is("one¶ Two \"Three\"", "one,Two");
    Is("“Wait” *She waits*", "Wait,waits");
    Ok("spelling: places are right", SpellText.Words("oh my wrod").All(w => "oh my wrod".Substring(w.Start, w.Text.Length) == w.Text));
    Ok(
        "spelling: plurals of known words",
        SpellText.Forms("Lalafells").Contains("lalafell") && SpellText.Forms("Miqo’te's").Contains("miqo'te")
    );
    string[] have = ["de-DE", "en-AU", "en-GB", "en-US"];
    Ok("spelling: the exact language", WindowsSpeller.Best(have, ["en-GB", "de-DE"]) == "en-GB");
    Ok("spelling: a relative", WindowsSpeller.Best(have, ["en-XX"]) == "en-US" && WindowsSpeller.Best(have, ["de-AT"]) == "de-DE");
    Ok("spelling: the next wish", WindowsSpeller.Best(have, ["fr-FR", "de-DE"]) == "de-DE");
    Ok("spelling: none at all", WindowsSpeller.Best([], ["en-GB"]) == "");

    var trouble = new List<Exception>();
    var real = new Spelling(() => new WindowsSpeller(), () => ["Lalafell"], trouble.Add);
    real.Use("en-GB");
    IReadOnlyList<SpellText.Word> seen = [];
    IReadOnlyList<string>? ideas = null;
    for (var i = 0; i < 300 && (seen.Count == 0 || ideas is null); i++)
    {
        seen = real.Find("I recieve colour from a lalafell");
        ideas = real.Suggest("recieve");
        Thread.Sleep(10);
    }
    Ok(
        "spelling: Windows finds a typo",
        trouble.Count == 0 && seen.Count == 1 && seen[0].Text == "recieve",
        string.Join(",", seen.Select(w => w.Text)) + string.Join(",", trouble.Select(t => t.Message))
    );
    Ok("spelling: and knows better", ideas?.FirstOrDefault() == "receive", ideas is null ? "nothing" : string.Join(",", ideas));
    var clock = System.Diagnostics.Stopwatch.StartNew();
    real.Dispose();
    Ok("spelling: stops at once", clock.ElapsedMilliseconds < 500, clock.ElapsedMilliseconds);
    var none = new Spelling(() => throw new InvalidOperationException("none here"), () => [], trouble.Add);
    none.Use("");
    for (var i = 0; i < 100 && !none.Broken; i++)
        Thread.Sleep(5);
    Ok("spelling: a PC without it just goes without", none.Broken && none.Find("recieve").Count == 0 && trouble.Count == 1);
    none.Dispose();
}

{
    var answers = new Dictionary<string, string?>
    {
        ["teh"] = "the",
        ["alot"] = "a lot",
        ["cat"] = "",
    };
    var f = new AutoFix(w => answers.GetValueOrDefault(w));
    var t0 = new DateTime(2026, 1, 1);
    Ok("autofix: at the end", f.Step("teh", "teh ", 4, t0) == ("the ", 4));
    Ok("autofix: Backspace", f.Step("the ", "the", 3, t0) == ("teh ", 4));
    Ok("autofix: then not again", f.Step("teh", "teh ", 4, t0) is null);
    f = new AutoFix(w => answers.GetValueOrDefault(w));
    Ok("autofix: in the middle", f.Step("so teh end", "so teh  end", 7, t0) == ("so the  end", 7));
    Ok("autofix: longer", f.Step("I alot", "I alot ", 7, t0) == ("I a lot ", 8));
    Ok(
        "autofix: other typing ends the way back",
        f.Step("I a lot ", "I a lot x", 9, t0) is null && f.Step("I a lot x", "I a lot ", 8, t0) is null
    );
    Ok("autofix: fine words", f.Step("cat", "cat ", 4, t0) is null);
    Ok("autofix: waits for the answer", f.Step("adn", "adn ", 4, t0) is null);
    answers["adn"] = "and";
    Ok("autofix: and takes it", f.Step("adn ", "adn ", 4, t0.AddMilliseconds(100)) == ("and ", 4));
    answers.Remove("adn");
    f.Step("adn", "adn ", 4, t0);
    answers["adn"] = "and";
    Ok("autofix: but not late", f.Step("adn ", "adn ", 4, t0.AddSeconds(1)) is null);
    Ok("autofix: pasting is left alone", f.Step("", "teh ", 4, t0) is null);
    Ok("autofix: nor commands", f.Step("/teh", "/teh ", 5, t0) is null);
    Ok(
        "autofix: written the same way",
        AutoFix.InEnglish("Becuase") == "Because"
            && AutoFix.InEnglish("BECUASE") == "BECAUSE"
            && AutoFix.InEnglish("alot") == "a lot"
            && AutoFix.InEnglish("cat") == ""
    );
    foreach (var lang in new[] { "en-GB", "en-US" })
    {
        using var real = new WindowsSpeller();
        if (!real.Languages.Contains(lang))
            continue;
        real.Use(lang);
        Ok(
            "autofix: Windows, " + lang,
            real.IsWrong("teh", out var the)
                && the == "the"
                && real.IsWrong("lalafell", out var no)
                && no == ""
                && !real.IsWrong("cat", out _),
            the
        );
    }
}

{
    var use = new Dictionary<string, Habit>();
    var d = new DateTime(2026, 1, 1);
    for (var i = 0; i < 5; i++)
        Habits.Use(use, "old", d);
    for (var i = 0; i < 2; i++)
        Habits.Use(use, "new", d.AddDays(1));
    Ok("habits: most used first", Habits.Top(use, d.AddDays(1)).SequenceEqual(["old", "new"]));
    for (var i = 0; i < 2; i++)
        Habits.Use(use, "new", d.AddDays(60));
    Ok("habits: old ones sink", Habits.Top(use, d.AddDays(60)).SequenceEqual(["new", "old"]));
    for (var i = 0; i < 400; i++)
        Habits.Use(use, "x" + i, d.AddDays(61));
    Ok("habits: not without end", use.Count == 150 && use.ContainsKey("x399"), use.Count);
}

{
    var list = new List<Mute>();
    var m = new Mutes(list, "run1");
    var d = new DateTime(2026, 1, 1);
    m.Add("Hale Winter", "Odin", d.AddHours(1));
    m.Add("Juno Farrow", "Odin", null);
    Ok(
        "mute: by name and world",
        m.Has("Hale Winter", "Odin") && m.Has("Hale Winter", "") && !m.Has("Hale Winter", "Zodiark") && !m.Has("Corin Bly", "Odin")
    );
    Ok(
        "mute: time left",
        Mutes.Left(list[0], d) == "60 minutes left"
            && Mutes.Left(list[0], d.AddMinutes(59.5)) == "1 minute left"
            && Mutes.Left(list[1], d) == "until you log out"
    );
    Ok("mute: ends", !m.Expire(d.AddMinutes(59)) && m.Expire(d.AddHours(1)) && list.Count == 1);
    Ok("mute: a reload keeps it", new Mutes(list, "run1").All.Count == 1);
    Ok("mute: a new game doesn't", new Mutes(list, "run2").All.Count == 0);
}

Ok(
    "emoji only",
    Emoji.Only(":pizza:") == 1
        && Emoji.Only(" :pizza: :cat:🍕 ") == 3
        && Emoji.Only(":pizza: hi") == 0
        && Emoji.Only(":oh:") == 0
        && Emoji.Only("") == 0
);
Ok(
    "emoji names",
    Emoji.Names("a 🍕 :pizza: b :cat: :nope:").SequenceEqual(["pizza", "cat2"]),
    string.Join(",", Emoji.Names("a 🍕 :pizza: b :cat: :nope:"))
);

{
    double Apart(uint a, uint b)
    {
        static uint Rgb(uint c) => ((c & 255) << 16) | (c & 0xFF00) | ((c >> 16) & 255);
        return NameColours.Apart(Rgb(a), Rgb(b));
    }
    double Least(uint[] set) => set.SelectMany((a, i) => set.Skip(i + 1).Select(b => Apart(a, b))).Min();
    Ok("colours: 30 of each", NameColours.Dark.Distinct().Count() == 30 && NameColours.Light.Distinct().Count() == 30);
    Ok(
        "colours: none alike",
        Least(NameColours.Dark) > 0.05 && Least(NameColours.Light) > 0.05,
        Least(NameColours.Dark) + " " + Least(NameColours.Light)
    );
    Ok(
        "colours: none greyish",
        NameColours
            .Dark.Concat(NameColours.Light)
            .All(x =>
                Math.Max(Math.Max(x & 255, (x >> 8) & 255), (x >> 16) & 255) - Math.Min(Math.Min(x & 255, (x >> 8) & 255), (x >> 16) & 255)
                > 60
            ),
        ""
    );
    var kept = new Dictionary<string, int>();
    var c = new NameColours(kept);
    var rng = new Random(5);
    var names = Enumerable.Range(0, 400).Select(i => $"Name{rng.Next(100000)} Test").Distinct().ToList();
    var (shared, least) = (0, 9.0);
    for (var i = 0; i < names.Count; i++)
    {
        c.Meet(names[i]);
        if (names.Skip(Math.Max(0, i - 12)).Take(Math.Min(i, 12)).Any(n => c.Of(n) == c.Of(names[i])))
            shared++;
        foreach (var n in names.Skip(Math.Max(0, i - 6)).Take(Math.Min(i, 6)))
            least = Math.Min(
                least,
                Math.Min(
                    Apart(NameColours.Dark[c.Of(n)], NameColours.Dark[c.Of(names[i])]),
                    Apart(NameColours.Light[c.Of(n)], NameColours.Light[c.Of(names[i])])
                )
            );
    }
    Ok("colours: nor looks like one of the last 6", least > 0.08, least);
    Ok("colours: no newcomer shares with the last 12", shared == 0, shared);
    Ok("colours: not kept without end", kept.Count <= 300, kept.Count);
    var alone = new NameColours([]);
    alone.Meet("Hale Winter");
    Ok("colours: alone you get your own", alone.Of("Hale Winter") == NameColours.Leaning("Hale Winter"));
    Ok("colours: remembered", kept.All(k => new NameColours(kept).Of(k.Key) == k.Value));
}

{
    List<(int, Guid, int, string, string, string, long, Mood, int, int, MoodMods, Guid, MoodChain, string, string, bool)> theirs =
    [
        (
            1,
            Guid.NewGuid(),
            210201,
            "[Color=5]A[/COLOR] [i]b[/i]",
            "x [glow=Red]y[/glow]\nz [note]",
            null!,
            -1,
            Mood.Special,
            3,
            1,
            (MoodMods)127,
            Guid.Empty,
            MoodChain.TimerExpired,
            "p",
            null!,
            true
        ),
    ];
    var json = Newtonsoft.Json.JsonConvert.SerializeObject(theirs);
    var ours = Newtonsoft.Json.JsonConvert.DeserializeObject<
        List<(int, Guid, int, string, string, string, long, int, int, int, uint, Guid, int, string, string, bool)>
    >(json);
    var read = Moodle.Read(ours);
    Ok("moodles: read across", read is [{ Icon: 210203, Title: "A b", Text: "x y\nz [note]" }], read.FirstOrDefault());
    Ok("moodles: the last field too", ours![0].Item16 && ours[0].Item8 == 2);
    Ok(
        "moodles: long text is cut",
        Moodle.Clean(new string('a', 9) + "😀b", 10) == "aaaaaaaaa…",
        Moodle.Clean(new string('a', 9) + "😀b", 10)
    );
    Ok("moodles: nothing is nothing", Moodle.Clean(null, 5) == "" && Moodle.Read(null).Count == 0);
}

{
    string Parts(float[] needed, float[] shares, float room) =>
        string.Join(" ", SideSize.Split(needed, shares, room, 65).Select(p => MathF.Round(p)));
    Ok("side tabs: all fit", Parts([80, 90, 60], [1, 1, 1], 300) == "80 90 60");
    Ok("side tabs: the same for each", Parts([900, 900, 900], [1, 1, 1], 300) == "100 100 100");
    Ok("side tabs: as they were given", Parts([900, 900], [1, 2], 300) == "100 200");
    Ok("side tabs: what one doesn't need goes to the others", Parts([40, 900, 900], [1, 1, 1], 300) == "40 130 130");
    Ok(
        "side tabs: never too small to read",
        Parts([900, 900, 900], [0.01f, 1, 1], 300) == "65 118 118",
        Parts([900, 900, 900], [0.01f, 1, 1], 300)
    );
    Ok("side tabs: also when there is no room", Parts([900, 900, 900], [0.01f, 1, 1], 90) == "30 30 30");
}

{
    var given = new Dictionary<string, string>();
    var names = new Nicknames(given);
    names.Give("Juno Farrow@Kujata", " Bee ");
    Ok("nicknames: by name and world", names.Of("Juno Farrow", "Kujata") == "Bee" && names.Of("Juno Farrow", "Siren") == "");
    Ok(
        "nicknames: who is called that",
        names.Like("be").SetEquals([("Juno Farrow", "Kujata")]) && names.Like("").Count == 0 && names.Like("x").Count == 0
    );
    Ok("nicknames: or by the name alone", names.Of("Juno Farrow", "") == "Bee");
    names.Give("Juno Farrow@Kujata", new string('a', Nicknames.Longest - 1) + "😀");
    Ok("nicknames: no half letters at the end", names.Of("Juno Farrow", "Kujata") == new string('a', Nicknames.Longest - 1));
    names.Give("Juno Farrow@Kujata", "Juno Farrow");
    Ok("nicknames: the name itself isn't one", given.Count == 0 && names.Of("Juno Farrow", "Kujata") == "");
}

{
    var list = new List<AltGroup>();
    var alts = new Alts(list);
    (string, string) A = ("Hale Winter", "W"),
        B = ("Juno Farrow", "W"),
        C = ("Corin Bly", "X"),
        D = ("Sela Marsh", "W");
    Ok("alts: alone", alts.Main("Hale Winter") == "Hale Winter" && alts.Everyone("Hale Winter", "W").Count == 1);
    alts.Link(B, A);
    Ok("alts: the known one is the main one", alts.Main("Juno Farrow") == "Hale Winter" && alts.Main("Hale Winter") == "Hale Winter");
    alts.Link(A, C);
    alts.Link(A, C);
    alts.Link(A, A);
    Ok("alts: a third joins, once", list.Count == 1 && list[0].Who.Count == 3 && alts.Main("Corin Bly") == "Hale Winter");
    alts.Lead("Corin Bly@X");
    Ok("alts: another main one", alts.Main("Juno Farrow") == "Corin Bly");
    Ok("alts: a world matters", alts.Of("Juno Farrow", "X") is null);
    alts.Link(D, ("Miri Ashdown", "W"));
    alts.Link(D, A);
    Ok(
        "alts: two groups become one",
        list.Count == 1 && list[0].Who.Count == 5 && alts.Main("Sela Marsh") == "Corin Bly",
        string.Join(",", list.Select(l => l.Who.Count))
    );
    foreach (var k in list[0].Who.Skip(1).ToList())
        alts.Unlink(k);
    Ok("alts: one left is nobody's alt", list.Count == 0 && alts.Main("Juno Farrow") == "Juno Farrow");
    string? World(string w) => w.ToLowerInvariant() == "phoenix" ? "Phoenix" : null;
    Ok(
        "alts: typed",
        Alts.Read(" hale  winter@phoenix ", "", World) == ("Hale Winter", "Phoenix")
            && Alts.Read("K'aila Tia", "W", World) == ("K'aila Tia", "W")
    );
    Ok(
        "alts: typed wrong",
        new[] { "Hale", "Hale Winter@Nowhere", "a b@c@d", "", "Hale Winter Moon", "Hale W1nter" }.All(s => Alts.Read(s, "W", World) is null)
            && Alts.Read("Hale Winter", "", World) is null
    );
}

{
    var dir = Path.Combine(Path.GetTempPath(), "murmur-quiet-" + Guid.NewGuid().ToString("N"));
    using (var h = new History(dir, (e, _) => throw e))
    {
        for (var i = 0; i < 300; i++)
            h.Add("W@W", Msg("cw1", "A B", "shell " + i));
        h.Add("W@W", Msg("tell:Old One@W", "Old One", "bye"));
        h.Add("W@W", Msg("tell:New One@W", "New One", "first"));
        for (var i = 0; i < 1500; i++)
            h.Add("W@W", Msg(Convs.Near, "C D", "say " + i));
        h.Add("W@W", Msg("tell:New One@W", "New One", "second"));
    }
    using (var h = new History(dir, (e, _) => throw e))
    {
        var l = h.Load("W@W", 1000);
        Ok(
            "a quiet channel is kept",
            l.Count(m => m.Conv == "cw1") == 200 && l.First(m => m.Conv == "cw1").Text == "shell 100",
            l.Count(m => m.Conv == "cw1")
        );
        Ok("the busy one as asked", l.Count(m => m.Conv == Convs.Near) == 999, l.Count(m => m.Conv == Convs.Near));
        Ok(
            "an open tell is whole, an old one stays away",
            l.Count(m => m.Conv == "tell:New One@W") == 2 && !l.Exists(m => m.Conv == "tell:Old One@W")
        );
        Ok("still in order", l[^1].Text == "second" && l.FindIndex(m => m.Conv == "cw1") < l.FindIndex(m => m.Conv == Convs.Near));
        Ok("none if none are wanted", h.Load("W@W", 0).Count == 0);
    }
    Directory.Delete(dir, true);
}

{
    // Chat that is kept for good: older days are packed, and an index tells which ones a search can skip.
    var dir = Path.Combine(Path.GetTempPath(), "murmur-kept-" + Guid.NewGuid().ToString("N"));
    var folder = Path.Combine(dir, "W@W");
    var today = DateTime.Today;
    var errors = new List<string>();
    void Fail(Exception e, string what) => errors.Add(what + ": " + e.Message);
    ChatMessage At(int daysAgo, int second, string conv, string name, string text, bool mention = false) =>
        new()
        {
            Time = today.AddDays(-daysAgo).AddHours(12).AddSeconds(second),
            Type = Convs.IsTell(conv) ? XivChatType.TellIncoming : XivChatType.Say,
            Conv = conv,
            Name = name,
            World = "W",
            Body = Encoding.UTF8.GetBytes(text),
            Text = text,
            Mention = mention,
        };
    string Day(int daysAgo, string ending) => SavedDay.Path(folder, today.AddDays(-daysAgo), ending);
    void Tidy(History h)
    {
        for (var i = 0; h.TidyOne(); i++)
            if (i > 500)
                throw new TimeoutException("It never gets done");
    }
    LogReader.Result Look(LogReader logs, string words, LogReader.Person? who = null, params string[] from)
    {
        logs.Start(new LogReader.Query("W@W", default, words, from.ToHashSet(), who));
        LogReader.Result? last = null;
        while (logs.Busy)
        {
            last = logs.Take() ?? last;
            Thread.Sleep(1);
        }
        return last!;
    }
    string Texts(IEnumerable<ChatMessage> all) => string.Join("|", all.Select(m => m.Text));

    using (var h = new History(dir, Fail))
        for (var d = 0; d < 30; d++)
        {
            for (var i = 0; i < 40; i++)
                h.Add("W@W", At(d, i, Convs.Near, i % 2 == 0 ? "Juno Farrow" : "K'aila Tia", $"day {d} line {i} + \"quoted\" ♥ さくら"));
            if (d == 25)
                h.Add("W@W", At(d, 50, "tell:Nell Ashby@W", "Nell Ashby", "Zucchini festival"));
            if (d == 26)
                h.Add("W@W", At(d, 50, Convs.Near, "Juno Farrow", "\u212Aelvin"));
            if (d == 27)
                h.Add("W@W", At(d, 50, Convs.Party, "Sela Marsh", "hey Wren", true));
        }
    var before = Directory.GetFiles(folder).ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes);
    Ok("kept: a file for each day", before.Count == 30, before.Count);

    string[] searches =
    [
        "zucchini",
        "FESTIVAL",
        "day 3 line",
        "さくら",
        "くら",
        "♥",
        "juno",
        "K'AILA",
        "line 39",
        "x",
        "ay",
        "nothing like it",
        "\"quoted\"",
    ];
    var plain = new List<string>();
    var whole = "";
    using (var h = new History(dir, Fail))
    using (var logs = new LogReader(h))
    {
        whole = Texts(h.Load("W@W", 5000));
        plain.AddRange(searches.Select(w => Texts(Look(logs, w).Messages)));
        var far = new List<float>();
        logs.Start(new LogReader.Query("W@W", default, "e", new HashSet<string>(), null));
        LogReader.Result? ended = null;
        while (logs.Busy)
        {
            far.Add(logs.Done);
            ended = logs.Take() ?? ended;
        }

        Ok(
            "logs: how far it is only goes up",
            ended is { Messages.Count: > 0 } && far.Zip(far.Skip(1)).All(p => p.Second >= p.First) && far.All(p => p is >= 0 and <= 1),
            string.Join(" ", far.Distinct())
        );
        Ok("logs: and is all of it in the end", logs.Done == 1);
        Ok("kept: found without an index", plain[0] == "Zucchini festival" && plain[1] == plain[0] && plain[^2] == "", plain[0]);
        Tidy(h);
        Ok(
            "kept: older days are packed",
            Directory.GetFiles(folder, "*.gz").Length == 30 - History.PackAfter,
            Directory.GetFiles(folder, "*.gz").Length
        );
        Ok(
            "kept: recent ones aren't",
            File.Exists(Day(History.PackAfter - 1, SavedDay.Plain)) && !File.Exists(Day(History.PackAfter, SavedDay.Plain))
        );
        Ok("kept: nothing is left over", Directory.GetFiles(folder, "*.tmp").Length == 0 && !h.TidyOne());
        Ok(
            "kept: each day is the same as it was",
            before.All(b =>
            {
                using var read = new SavedDay();
                read.Read(folder, SavedDay.Of(b.Key)!.Value);
                return read.Bytes.SequenceEqual(b.Value);
            })
        );
        Ok("kept: all of it loads the same", Texts(h.Load("W@W", 5000)) == whole && h.Days("W@W").Count == 30);
        for (var i = 0; i < searches.Length; i++)
            Ok("kept: the index finds the same for " + searches[i], Texts(Look(logs, searches[i]).Messages) == plain[i]);
        var nell = h.Load("W@W", 5000).First(m => m.Name == "Nell Ashby");
        logs.Start(
            new LogReader.Query("W@W", default, "bee", new HashSet<string>(), null)
            {
                Named = new HashSet<(string, string)> { (nell.Name, nell.World) },
            }
        );
        LogReader.Result? called = null;
        while (logs.Busy)
            called = logs.Take() ?? called;
        Ok("kept: found by a nickname that isn't in there", Texts(called!.Messages) == "Zucchini festival", Texts(called.Messages));

        var all = Look(logs, "zucchini");
        Ok(
            "kept: every player and channel can be picked",
            all.People.Select(p => p.Name).SequenceEqual(["Juno Farrow", "K'aila Tia", "Nell Ashby", "Sela Marsh"])
                && all.Channels.SequenceEqual([Sources.Say, Convs.Party, Sources.Tells]),
            string.Join(",", all.People.Select(p => p.Name)) + " " + string.Join(",", all.Channels)
        );
        Ok("kept: one player", Texts(Look(logs, "", new LogReader.Person("Nell Ashby", "W")).Messages) == "Zucchini festival");
        Ok("kept: one channel", Texts(Look(logs, "", null, Convs.Party).Messages) == "hey Wren");
        foreach (
            var (pattern, count) in new[]
            {
                ("zuc+hini", 1),
                ("^day [57] line 3\\d", 20),
                ("FEST.*al$", 1),
                ("day 1?3 line 39", 2),
                ("nell|sela", 2),
                ("line \\d{3}", 0),
                ("kelvin", 1),
            }
        )
        {
            logs.Start(new LogReader.Query("W@W", default, "", new HashSet<string>(), null) { Pattern = Pattern.Read(pattern, out _) });
            LogReader.Result? got = null;
            while (logs.Busy)
            {
                got = logs.Take() ?? got;
                Thread.Sleep(1);
            }
            Ok("kept: the pattern " + pattern, got!.Messages.Count == count, got.Messages.Count);
        }
        var known = h.Index("W@W", new Filter { Words = "zucchini" }, false, default).Days;
        Ok(
            "kept: only one day has to be read",
            known.Count == 29 && known.Count(d => d.Value) == 1,
            (known.Count, known.Count(d => d.Value))
        );

        string Back(Filter f) => Texts(h.Before("W@W", DateTime.Now, 0, f, _ => true, 300, default).Found);
        Ok("kept: an old tell", Back(new Filter { Convs = ["tell:Nell Ashby@W"] }) == "Zucchini festival");
        Ok("kept: an old mention", Back(new Filter { Mentions = true }) == "hey Wren");
        Ok("kept: an old kind", Back(new Filter { Kinds = (c, t) => Kind.MayHave([Convs.Party], c, t) }) == "hey Wren");
    }

    // The game closed between packing a day and removing the text.
    File.WriteAllBytes(Day(20, SavedDay.Plain), before[Path.GetFileName(Day(20, SavedDay.Plain))]);
    // Something was added to a day that is packed.
    File.AppendAllText(Day(21, SavedDay.Plain), SavedLine.Write(At(21, 90, Convs.Near, "Tam Reed", "a late one")) + "\n");
    // And packing one was cut short.
    File.WriteAllText(Day(22, ".tmp"), "half");
    using (var h = new History(dir, Fail))
    using (var logs = new LogReader(h))
    {
        Ok(
            "kept: a day that is there twice counts once",
            Look(logs, "day 20 line").Messages.Count == 40,
            Look(logs, "day 20 line").Messages.Count
        );
        Ok("kept: what was added later is found", Texts(Look(logs, "late one").Messages) == "a late one");
        Tidy(h);
        Ok(
            "kept: and still after tidying",
            Texts(Look(logs, "late one").Messages) == "a late one" && Look(logs, "day 21 line").Messages.Count == 40
        );
        Ok(
            "kept: with one file for each day again",
            Directory.GetFiles(folder, "*.tmp").Length == 0
                && !File.Exists(Day(20, SavedDay.Plain))
                && !File.Exists(Day(21, SavedDay.Plain))
                && Look(logs, "day 20 line").Messages.Count == 40
        );
    }

    var index = SearchIndex.Path(folder);
    var good = File.ReadAllBytes(index);
    foreach (
        var (what, broken) in new (string, byte[])[]
        {
            ("cut short", good[..(good.Length / 2)]),
            ("damaged", [.. good.Select((b, i) => i == good.Length / 2 ? (byte)(b ^ 0xFF) : b)]),
            ("something else", Encoding.UTF8.GetBytes("not an index at all")),
            ("empty", []),
        }
    )
    {
        File.WriteAllBytes(index, broken);
        using var h = new History(dir, Fail);
        using var logs = new LogReader(h);
        Ok(
            $"kept: found with an index that is {what}",
            Texts(Look(logs, "zucchini").Messages) == "Zucchini festival" && Look(logs, "ay").Messages.Count == plain[10].Split('|').Length
        );
        Tidy(h);
        Ok(
            $"kept: an index that is {what} is made again",
            h.Index("W@W", new Filter(), false, default) is { Untidy: false, Days.Count: 29 }
        );
    }

    Ok("kept: nothing went wrong until here", errors.Count == 0, string.Join("; ", errors));
    var packed = Day(25, SavedDay.Packed);
    File.WriteAllBytes(packed, [.. File.ReadAllBytes(packed).Select((b, i) => i > 60 && i < 90 ? (byte)0 : b)]);
    using (var h = new History(dir, Fail))
    using (var logs = new LogReader(h))
    {
        Ok(
            "kept: a damaged day doesn't stop the others",
            Look(logs, "line 39").Messages.Count >= 29 && errors.Count > 0,
            Look(logs, "line 39").Messages.Count
        );
        File.Delete(index);
        Tidy(h);
        Ok("kept: nor the index", h.Index("W@W", new Filter(), false, default).Days.Count == 28 && File.Exists(packed));
        h.Prune(10, 10);
        Ok(
            "kept: old days are deleted when asked",
            h.Days("W@W").Count == 11 && Directory.GetFiles(folder, "*.gz").Length == 3,
            h.Days("W@W").Count
        );
        Ok("kept: 0 days is forever", Run(() => h.Prune(0, 0)) && h.Days("W@W").Count == 11);
    }
    using (var h = new History(dir, Fail))
    {
        Tidy(h);
        Ok("kept: and the index forgets them", h.Index("W@W", new Filter(), false, default) is { Untidy: false, Days.Count: 10 });
        File.WriteAllText(Path.Combine(folder, "mine.txt"), "not Murmur's");
        h.DeleteAll();
        Ok(
            "kept: deleting takes everything of Murmur's",
            Directory.GetFiles(folder).Select(Path.GetFileName).SequenceEqual(["mine.txt"]),
            string.Join(",", Directory.GetFiles(folder).Select(Path.GetFileName))
        );
    }
    Directory.Delete(dir, true);

    bool Run(System.Action a)
    {
        a();
        return true;
    }

    string[] patterns =
    [
        "sold .* \\d+ gil",
        "ab?c",
        "colou?r",
        "hel+o",
        "a{0}bcd",
        "ab{2,3}cd",
        "[abc]def",
        "[^]x]yz",
        "[]a]bc",
        "(foo)?bar",
        "foo|bar",
        "x\\.yes",
        "\\x41bc",
        "[a\\]b]cd",
        "abc*?def",
        "gil",
        "a",
        "",
        "^the end$",
        "\\bword\\b",
        "[a-z-[aeiou]]tok",
        "ab{",
        "a.c def",
        "\\d\\d:\\d\\d",
    ];
    string[] said =
    [
        "Sold a hat for 500 gil",
        "ac",
        "abc",
        "color",
        "colour",
        "helllo",
        "helo",
        "bcd",
        "abbcd",
        "abbbcd",
        "adef",
        "cdef",
        "qyz",
        "]bc",
        "abc",
        "bar",
        "foobar",
        "foo",
        "x.yes",
        "Abc",
        "]cd",
        "bcd",
        "abdef",
        "abcccdef",
        "the end",
        "a word here",
        "ntok",
        "ab{",
        "axc def",
        "20:30",
    ];
    var hidden = patterns
        .SelectMany(p => said.Where(s => Pattern.Read(p, out _)!.IsMatch(s)).Select(s => (p, s)))
        .Where(m => !Pattern.Sure(m.p).TrueForAll(part => m.s.Contains(part, StringComparison.OrdinalIgnoreCase)))
        .ToList();
    Ok("pattern: never leaves out something that matches", hidden.Count == 0, string.Join("; ", hidden));
    Ok(
        "pattern: what has to be there",
        Pattern.Sure("sold .* \\d+ gil").SequenceEqual(["sold ", " gil"]) && Pattern.Sure("colou?r").SequenceEqual(["colo"]),
        string.Join(",", Pattern.Sure("sold .* \\d+ gil"))
    );
    Ok("pattern: a mistake says so", Pattern.Read("(ab", out var why) is null && why.Contains("mistake"), why);
    Ok("pattern: and what can't be used", Pattern.Read("(?=a)b", out why) is null && why.Contains("look-arounds"), why);
    Ok("pattern: or is too big", Pattern.Read(@"(\w{500}){500}", out why) is null && why.Contains("Too big"), why);

    // The search in the chat puts what was saved in front of what is loaded.
    var (one, two, three) = (At(1, 1, Convs.Near, "A B", "hi"), At(1, 2, Convs.Near, "A B", "hi"), At(0, 5, Convs.Near, "A B", "new"));
    ChatMessage Saved(ChatMessage m) =>
        At((today - m.Time.Date).Days, (int)(m.Time - m.Time.Date.AddHours(12)).TotalSeconds, m.Conv, m.Name, m.Text);
    var both = LogReader.Together([Saved(one), Saved(two), Saved(two), Saved(three)], [two, three]);
    Ok(
        "together: none twice, none missing",
        both.Count == 4 && both[0].Text == "hi" && ReferenceEquals(both[^1], three) && both.Contains(two),
        both.Count
    );
}

{
    var d = new Dock();
    (float, float) At(float full = 400) => Docks.Along(d, full, 150, 30, 200);
    void Pull(bool end, float to) => Docks.Pull(d, end, to, 400, 150, 30, 200, 10);
    Ok("dock ends: the whole side at first", At() == (0, 400), At());
    Pull(true, 300);
    Ok("dock ends: shorter", At() == (0, 300) && At(800) == (0, 600), At());
    Pull(true, 395);
    Ok("dock ends: stays at the corner", d.End == 1 && At() == (0, 400), At());
    Pull(true, 520);
    Ok("dock ends: over what is around the corner", At() == (0, 600), At());
    Pull(false, 100);
    Ok("dock ends: from the other end", At() == (100, 600), At());
    Pull(false, -28);
    Ok("dock ends: over there too", At() == (-30, 600), At());
    Pull(true, -500);
    Ok("dock ends: some of it is left", At() == (-30, 150), At());
    (d.Start, d.End) = (0.9f, 1);
    Ok("dock ends: also when the chat got smaller", At(200) == (50, 200) && At(100) == (0, 100), At(200));
}

{
    string Tree(DockPart p) => p.IsSplit() ? $"({Tree(p.A!)}{(p.Down ? "/" : "|")}{Tree(p.B!)})" : string.Join("+", p.Tabs);
    string All(List<Dock> d) => string.Join(" ", d.Select(x => Tree(x.Root)));
    var d = new List<Dock>();
    Docks.Sync(d, ["a", "b", "c"]);
    Ok("each panel starts alone", All(d) == "a b c", All(d));
    Docks.Drop(d, d[1], d[0].Root, DockSide.Middle);
    Ok("dropped as a tab", All(d) == "a+b c" && d[0].Root.Open == "b", All(d));
    Docks.Drop(d, d[1], d[0].Root, DockSide.Left);
    Ok("dropped on the left", All(d) == "(c|a+b)", All(d));
    var o = Docks.Take(d, d[0], "a");
    Ok("taken out", d.Count == 2 && Tree(o.Root) == "a" && d.Exists(x => Tree(x.Root) == "(c|b)"), All(d));
    Ok("no two windows share a name", d.Select(x => x.Id).Distinct().Count() == 2);
    Docks.Sync(d, ["b"]);
    Ok("a closed one leaves no gap", All(d) == "b", All(d));
    var broken = new List<Dock>
    {
        null!,
        new() { Id = "x", Root = null! },
        new()
        {
            Id = "y",
            Root = new DockPart
            {
                A = new DockPart { Tabs = ["b", "b", "gone"], Open = "gone" },
            },
        },
        new()
        {
            Id = "y",
            Root = new DockPart
            {
                A = new DockPart { Tabs = ["b"] },
                B = new DockPart { Tabs = ["c"], Open = "z" },
                Share = float.NaN,
            },
        },
    };
    Docks.Sync(broken, ["b", "c"]);
    var at = Docks.Layout(broken[0].Root, Vector2.Zero, new Vector2(100, 100), 4, _ => true);
    Ok(
        "damaged arrangements are mended",
        broken.SelectMany(x => x.Tabs()).Order().SequenceEqual(["b", "c"])
            && broken.Select(x => x.Id).Distinct().Count() == broken.Count
            && broken.All(x => x.Root.Leaves().All(l => l.Tabs.Contains(l.Open))),
        All(broken) + at
    );
    Vector2 P0 = new(0, 0),
        Sz = new(200, 200);
    Ok(
        "which side",
        Docks.SideAt(P0, Sz, 26, new(100, 10)) == DockSide.Middle
            && Docks.SideAt(P0, Sz, 26, new(100, 110)) == DockSide.Middle
            && Docks.SideAt(P0, Sz, 26, new(5, 110)) == DockSide.Left
            && Docks.SideAt(P0, Sz, 26, new(195, 110)) == DockSide.Right
            && Docks.SideAt(P0, Sz, 26, new(100, 195)) == DockSide.Below
    );
    Vector2 Wide = new(530, 190);
    Ok(
        "which side: a wide one is mostly left and right",
        Docks.SideAt(P0, Wide, 26, new(340, 54)) == DockSide.Right
            && Docks.SideAt(P0, Wide, 26, new(190, 120)) == DockSide.Left
            && Docks.SideAt(P0, Wide, 26, new(265, 100)) == DockSide.Middle
            && Docks.SideAt(P0, Wide, 26, new(265, 186)) == DockSide.Below
            && Docks.SideAt(P0, Wide, 26, new(265, 30)) == DockSide.Above
            && Docks.SideAt(P0, Wide, 26, new(500, 10)) == DockSide.Middle
    );
    Ok(
        "which side: where most of a smaller one is",
        Docks.SideAt(P0, Wide, 26, new(290, 100), (new(270, 90), new(250, 200))) == DockSide.Right
            && Docks.SideAt(P0, Wide, 26, new(290, 100), (new(10, 90), new(520, 200))) == DockSide.Middle
    );
    Ok(
        "which side: a tall one is mostly above and below",
        Docks.SideAt(P0, new(200, 500), 26, new(100, 120)) == DockSide.Above
            && Docks.SideAt(P0, new(200, 500), 26, new(100, 400)) == DockSide.Below
            && Docks.SideAt(P0, new(200, 500), 26, new(195, 260)) == DockSide.Right
    );
    List<ActionFolder> folders = [];
    var (looks, macros) = (ActionFolders.Add(folders, false), ActionFolders.Add(folders, true));
    List<CustomCommand> made = [new() { Name = "a" }, new() { Name = "b" }, new() { Name = "c" }];
    var (one, two, three) = (made[0], made[1], made[2]);
    ActionFolders.Put(made, one, looks);
    ActionFolders.Put(made, two, looks, one);
    Ok(
        "action folders: in, and next to another",
        made.SequenceEqual([three, two, one]) && made.Count(m => ActionFolders.Of(folders, m) == looks) == 2
    );
    ActionFolders.Put(made, two, looks, two);
    Ok("action folders: onto itself is nothing", made.SequenceEqual([three, two, one]));
    one.Macro = true;
    Ok("action folders: macros aren't in one for actions", ActionFolders.Of(folders, one) is null);
    ActionFolders.Place(folders, looks, macros, true);
    Ok("action folders: in another order", folders.SequenceEqual([macros, looks]) && looks.Id != macros.Id);
    ActionFolders.Remove(folders, made, looks);
    Ok("action folders: without it nothing is lost", made.Count == 3 && made.TrueForAll(m => m.Folder == ""));
    d = [];
    Docks.Join(d, "tell:a");
    Docks.Join(d, "tell:b");
    Docks.Join(d, "tell:a");
    Ok("tells join one window once", d is [{ Tells: true }] && All(d) == "tell:a+tell:b" && d[0].Root.Open == "tell:a", All(d));
}

var evening = new DateTime(2026, 1, 1, 19, 5, 0, DateTimeKind.Utc);
Ok("clock: server time", WorldClock.Read(ClockKind.Server, evening, true) == "19:05");
Ok("clock: twelve hours", WorldClock.Read(ClockKind.Server, evening, false) == "7:05 PM");
Ok("clock: local time", WorldClock.Read(ClockKind.Local, evening, true) == evening.ToLocalTime().ToString("HH:mm"));
Ok("clock: an Eorzean day is 70 minutes", WorldClock.Eorzea(evening.AddMinutes(70)) == WorldClock.Eorzea(evening).AddDays(1));
Ok("clock: it starts at midnight", WorldClock.Read(ClockKind.Eorzea, DateTime.UnixEpoch.AddSeconds(175 * 6), true) == "06:00");
Ok("clock: goes round", WorldClock.Next(ClockKind.Eorzea) == ClockKind.Local);
var log = new SoundLog();
var noon = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
Ok("sound: none is none", log.Note("a", null, false, noon) is null);
Ok("sound: playing is now", log.Note("a", noon, true, noon.AddSeconds(5)) is { Playing: true } a && a.Ago(noon.AddSeconds(5)) == "now");
Ok(
    "sound: remembered after the plugin forgot it",
    log.Note("a", null, false, noon.AddSeconds(36)) is { Playing: false } b && b.Ago(noon.AddSeconds(36)) == "31 s"
);
Ok("sound: minutes", new Heard(noon, false).Ago(noon.AddMinutes(4.5)) == "4 min");
Ok("sound: fades", new Heard(noon, false).Strength(noon.AddMinutes(6)) == 0 && new Heard(noon, true).Strength(noon) == 1);
Ok("sound: gone after an hour", log.Note("a", null, false, noon.AddHours(2)) is null);
Ok("sound: counts while it loads", log.StillPlaying("b", noon, false, noon.AddSeconds(1)));
Ok("sound: and while heard", log.StillPlaying("b", noon, true, noon.AddSeconds(9)));
Ok("sound: over once silent", !log.StillPlaying("b", noon, false, noon.AddSeconds(10)));
Ok("sound: someone else's copy doesn't bring it back", !log.StillPlaying("b", noon, true, noon.AddSeconds(11)));
Ok("sound: until loaded again", log.StillPlaying("b", noon.AddSeconds(20), true, noon.AddSeconds(21)));
Ok("refresh: told", SyncState.Refresh("[PlayerSync] Your PlayerSync token will refresh in about 5 minutes.") == TimeSpan.FromMinutes(5));
Ok("refresh: other talk isn't", SyncState.Refresh("my token will refresh soon") is null);
Ok(
    "refresh: counts down and ends",
    SyncState.Note("P", "Connected", noon.AddMinutes(5), noon) == "P refreshes in 5 min"
        && SyncState.Note("P", "Connected", noon, noon) == "P refreshes any moment"
        && SyncState.Note("P", "Connected", noon, noon.AddMinutes(3)) == ""
);
Ok(
    "refresh: states",
    SyncState.Note("P", "OAuthLoginTokenStale", null, noon).EndsWith("new login")
        && SyncState.Note("P", "Offline", null, noon).EndsWith("not connected")
        && SyncState.Note("P", "", null, noon) == ""
);
var mods = new ModLog();
List<string> dance = ["emote/dance01"];
const string Pap = "chara/human/c0801/animation/a0001/bt_common/emote/dance01.pap";
mods.Loaded(1, Pap, @"C:\mods\a.pap", noon);
mods.Loaded(2, Pap, Pap, noon);
Ok("mods: an animation plays", mods.Of(1, "a", () => dance, noon.AddSeconds(9)).Animation is { Playing: true });
Ok(
    "mods: and stops",
    mods.Of(1, "a", () => [], noon.AddSeconds(20)).Animation is { Playing: false } moved && moved.Last == noon.AddSeconds(9)
);
Ok("mods: the game's own doesn't count", mods.Of(2, "b", () => dance, noon.AddSeconds(9)) is (null, null));
Ok("mods: names match whole", mods.Of(1, "a", () => ["dance01x", "01"], noon.AddSeconds(21)).Animation is { Playing: false });
mods.Loaded(1, "vfx/x.avfx", @"|c|C:\mods\x.avfx", noon.AddSeconds(30));
Ok(
    "mods: the next one at an address starts fresh",
    mods.Of(1, "c", () => dance, noon.AddSeconds(31)) is (null, { } effect) && effect.Last == noon.AddSeconds(30)
);
mods.Loaded(1, Pap, Pap, noon.AddSeconds(32));
Ok("mods: other files don't matter", mods.Of(1, "c", () => dance, noon.AddSeconds(33)).Animation is null);
mods.Clear();
Ok("mods: a listed animation counts too", mods.Of(1, "d", () => dance, noon, [Pap.ToUpperInvariant()]).Animation is { Playing: true });
Ok("mods: only while they do it", mods.Of(3, "e", () => ["emote/bow"], noon, [Pap]).Animation is null);
Ok("mods: running VFX", mods.Of(3, "e", () => [], noon, null, true).Vfx is { Playing: true });
Ok("mods: and gone again", mods.Of(3, "e", () => [], noon.AddSeconds(9)).Vfx is { Playing: false } gone && gone.Last == noon);
mods.Prune(noon.AddHours(1));
Ok("mods: old ones go", mods.Of(1, "c", () => dance, noon.AddHours(1)) is (null, null));
Ok(
    "parts: off is told",
    (new SyncPair("Lightless", "u", PairKind.Direct, []) { Off = PairParts.Vfx | PairParts.Sounds }).OffText == "VFX, sounds off"
);
Ok("sync id: the chosen one, or the code", (new SyncPair("Lightless", "AB12", PairKind.Direct, []) { Alias = "MOON" }) is { Id: "MOON" });
Ok("sync id: without a chosen one", new SyncPair("Lightless", "AB12", PairKind.Direct, []) is { Id: "AB12" });
Ok(
    "pair kinds",
    SyncPair.KindOf(true, [true]) == PairKind.Direct
        && SyncPair.KindOf(false, [true]) == PairKind.Zone
        && SyncPair.KindOf(false, [true, false]) == PairKind.Shell
        && SyncPair.KindOf(false, []) == PairKind.Shell
);
Ok(
    "shells with a name come before codes",
    new SyncPair("PlayerSync", "u", PairKind.Shell, ["Tea Party", "MSS-0A1B2C3D4E5F", "Moonlit"])
        is { ShellText: "Tea Party, Moonlit and 1 without a name", KindText: "3 syncshells" }
);
Ok(
    "a shell with only a code keeps it",
    new SyncPair("Lightless", "u", PairKind.Direct, ["LLS-0A1B2C3D"]).ShellText == "Also in LLS-0A1B2C3D"
);
const long Mb = 1048576;
Ok("texture: BC7 1024 with one mip", ModCost.TextureSize(25650, 1024, 1024, 1, 1) == Mb);
Ok("texture: BC1 is half that", ModCost.TextureSize(13344, 1024, 1024, 1, 1) == Mb / 2);
Ok("texture: uncompressed is four times", ModCost.TextureSize(5200, 1024, 1024, 1, 1) == 4 * Mb);
Ok("texture: all mips add a third", ModCost.TextureSize(25650, 1024, 1024, 11, 1) is > 1398000 and < 1398200);
Ok(
    "texture: nonsense sizes count as nothing",
    ModCost.TextureSize(25650, 0, 1024, 1, 1) == 0 && ModCost.TextureSize(25650, 4000000, 4, 1, 1) == 0
);
Ok(
    "a mod's file is found on disk",
    ModCost.FileOnDisk("|a_1_ff|C:/mods/x.tex") == "C:/mods/x.tex" && ModCost.FileOnDisk("D:\\m\\x.mdl") == "D:\\m\\x.mdl"
);
Ok(
    "the game's own files are not mods",
    ModCost.FileOnDisk("chara/human/x.tex") is null && ModCost.FileOnDisk("|a|chara/x.tex") is null && ModCost.FileOnDisk("") is null
);
Ok(
    "sizes read well",
    (ModCost.Size(0), ModCost.Size(5000), ModCost.Size(186 * Mb), ModCost.Size(2150 * Mb)) == ("0 MB", "<1 MB", "186 MB", "2.1 GB")
);
{
    var time = Stopwatch.Frequency;
    var ms = Stopwatch.Frequency / 1000;
    var cost = new FrameCost(() => time);
    for (var i = 0; i < 101; i++)
    {
        using (cost.Of(Part.Rest))
        {
            time += ms;
            using (cost.Of(Part.Messages))
                time += (i == 50 ? 7 : 2) * ms;
            time += ms;
            using (cost.Of(Part.Settings))
            using (cost.Of(Part.Messages))
                time += ms;
        }

        cost.Frame();
        time += 5 * ms;
    }

    var near = (double a, double b) => Math.Abs(a - b) < 0.1;
    Ok("cost: time inside another part counts once", near(cost.Average(Part.Rest), 2) && near(cost.Average(Part.Messages), 2.05));
    cost.Note("a");
    cost.Note("b");
    cost.Frame();
    Ok("cost: says what happened in the last frame", cost.LastNotes == "a; b");
    cost.Frame();
    Ok("cost: and only in that one", cost.LastNotes == "");
    var quiet = new FrameCost(() => time) { Wanted = false };
    void Measured()
    {
        using (quiet.Of(Part.Rest))
            time += ms;
        quiet.Frame();
    }
    var before = time;
    for (var i = 0; i < 20; i++)
        Measured();
    Ok("cost: nothing is measured while it's off", !quiet.On && quiet.LastTotal == 0);
    quiet.Wanted = true;
    for (var i = 0; i < 3; i++)
        Measured();
    Ok("cost: it is once it's on", quiet.On && near(quiet.LastTotal, 1));
    quiet.Wanted = false;
    Measured();
    Measured();
    Ok("cost: and stops at once", !quiet.On && quiet.LastTotal == 0);
    time = before;
    Ok("cost: settings are left out", near(cost.Average(Part.Settings), 1) && near(cost.Milliseconds, 4.05));
    Ok("cost: the highest is of one frame", near(cost.Highest(Part.Messages), 7) && near(cost.Highest(Part.Rest), 2));
    var moments = Enumerable.Range(0, FrameCost.Moments).Select(cost.At).ToList();
    Ok(
        "cost: the graph shows the slow one",
        near(moments.Max(m => m.Milliseconds), 9) && moments.MaxBy(m => m.Milliseconds).Most == Part.Messages
    );
    Ok("cost: the graph ends now", moments[^1].Milliseconds > 0 && moments[0].Milliseconds == 0);
    time += 60 * Stopwatch.Frequency;
    cost.Frame();
    Ok("cost: a long wait empties the graph", Enumerable.Range(0, FrameCost.Moments).All(i => cost.At(i).Milliseconds == 0));

    var day = new FrameCost(() => time);
    void Drew(int milliseconds, double whole)
    {
        using (day.Of(Part.Rest))
        {
            time += ms;
            using (day.Of(Part.Messages))
                time += (milliseconds - 1) * ms;
        }
        day.Frame(whole);
        time += 10 * ms;
    }
    Drew(400, 500);
    for (var i = 0; i < 1000; i++)
        Drew(2, 20);
    Ok("cost: starting up isn't the slowest of the session", day.SlowFrames == 0 && near(day.Slowest.Milliseconds, 2), day.Slowest);
    Drew(9, 60);
    Drew(4, 90);
    Ok(
        "cost: the slowest of the session",
        near(day.Slowest.Milliseconds, 9)
            && day.Slowest.Most == Part.Messages
            && day.SlowFrames == 2
            && near(day.Session(Part.Messages), 8),
        (day.Slowest, day.SlowFrames)
    );
    Ok("cost: the longest frame of the game, and Murmur's part", near(day.Longest.Whole, 90) && near(day.Longest.Murmur, 4), day.Longest);
    var peak = Enumerable.Range(0, FrameCost.Moments).MaxBy(i => day.At(i).Milliseconds);
    Ok(
        "cost: what the slow one was made of",
        near(day.At(peak, Part.Messages), 8) && near(day.At(peak, Part.Rest), 1) && near(day.At(peak).Whole, 60),
        day.At(peak)
    );
    for (var i = 0; i < 1100; i++)
        Drew(2, 20);
    Ok(
        "cost: the session goes on for longer than the graph",
        near(day.Slowest.Milliseconds, 9) && near(day.Longest.Whole, 20) && near(day.Whole, 20)
    );
    day.StartOver();
    Ok("cost: and can start over", day is { SlowFrames: 0, Slowest.Milliseconds: 0 } && day.Session(Part.Messages) == 0);

    var slow = new FrameCost(() => time);
    slow.Frame();
    using (slow.Slow("quick one"))
        time += Stopwatch.Frequency / 1000;
    using (slow.Slow("slow one"))
        time += Stopwatch.Frequency / 200;
    slow.Frame();
    Ok("cost: slow steps are named", slow.LastNotes == "slow one 5.0", slow.LastNotes);

    var whole = new GameFrames();
    var stood = Enumerable.Range(0, 50).Count(_ => whole.Add(20, Doing.Nothing));
    Ok("game frames: an even pace is never long", stood == 0, stood);
    Ok("game frames: a sudden wait is", whole.Add(60, Doing.Focus) && !whole.Add(25, Doing.Focus) && !whole.Add(0, Doing.Focus));
    var told = whole.Take();
    Ok("game frames: told apart by what was going on", told == "frame 20.0/20.0 x50, focus 42.5/60.0 x2", told);
    Ok("game frames: and then from the start", whole.Take() == "");

    var pace = new Pace();
    TimeSpan Took(double ms) => pace.Rest(TimeSpan.FromMilliseconds(ms), TimeSpan.FromSeconds(3));
    Ok("pace: one slow look changes nothing", Took(80) == default && Took(2) == default && Took(3) == default);
    Ok("pace: several do", Took(10) == default && Took(11) == default && Took(15).TotalSeconds == 3);
    Took(900);
    Took(900);
    Ok("pace: never more than three times the usual on top", Took(900).TotalSeconds == 9);
    Ok("pace: and back at once", Took(1) == default);
}

Ok("counts read well", (ModCost.Count(950), ModCost.Count(240_400), ModCost.Count(1_240_000)) == ("950", "240k", "1.2M"));
{
    var dir = Path.Combine(Path.GetTempPath(), "murmur-keep-" + Guid.NewGuid().ToString("N"));
    var folder = Path.Combine(dir, "W@W");
    var wrong = new List<string>();
    const string Who = "tell:Tam Reed@W";
    ChatMessage Line(int days, int i, string conv) =>
        new()
        {
            Time = DateTime.Today.AddDays(-days).AddHours(10).AddMinutes(i),
            Type = conv == Convs.Near ? XivChatType.Say : XivChatType.TellIncoming,
            Conv = conv,
            Name = "Tam Reed",
            World = "W",
            Body = Encoding.UTF8.GetBytes($"day {days} line {i}"),
            Text = $"day {days} line {i}",
        };
    string File2(int days, string ending) => SavedDay.Path(folder, DateTime.Today.AddDays(-days), ending);
    // Day 15 has no tells, day 16 nothing else.
    using (var h = new History(dir, (e, w) => wrong.Add(w + e.Message)))
        for (var d = 0; d < 30; d++)
        for (var i = 0; i < 20; i++)
            h.Add("W@W", Line(d, i, d != 15 && (d == 16 || i % 4 == 0) ? Who : Convs.Near));
    File.AppendAllText(File2(12, SavedDay.Plain), "something from another version\n");
    Dictionary<int, (int Tells, int Other)> Counts(History h) =>
        h.Days("W@W")
            .ToDictionary(
                d => (DateTime.Today - d).Days,
                d => (h.Read("W@W", d, new Filter()).Count(m => m.Conv == Who), h.Read("W@W", d, new Filter()).Count(m => m.Conv != Who))
            );
    void Tidied(int rest, int tells, Action<Dictionary<int, (int Tells, int Other)>, History> then)
    {
        using var h = new History(dir, (e, w) => wrong.Add(w + e.Message));
        h.Prune(rest, tells);
        var n = 0;
        while (h.TidyOne() && n < 500)
            n++;
        Ok("limits: it comes to an end", n < 500 && Directory.GetFiles(folder, "*.tmp").Length == 0, n);
        then(Counts(h), h);
    }
    string Show(Dictionary<int, (int Tells, int Other)> c) => string.Join(" ", c.Select(d => $"{d.Key}:{d.Value.Tells}/{d.Value.Other}"));

    Tidied(0, 0, (c, _) => Ok("limits: forever keeps everything", c.Count == 30 && c.Values.Sum(v => v.Tells + v.Other) == 600, Show(c)));
    var was = Directory.GetFiles(folder, "*.jsonl*").ToDictionary(f => f, File.ReadAllBytes);
    Tidied(40, 40, (c, _) =>
        Ok(
            "limits: the same for both changes no file",
            was.All(f => File.ReadAllBytes(f.Key).SequenceEqual(f.Value)) && c.Count == 30,
            Show(c)
        )
    );
    // The game closed right after this day was packed.
    using (var day = new SavedDay())
    {
        day.Read(folder, DateTime.Today.AddDays(-20));
        File.WriteAllBytes(File2(20, SavedDay.Plain), day.Bytes.ToArray());
    }
    var broken = File.ReadAllBytes(File2(25, SavedDay.Packed)).Select((b, i) => i is > 60 and < 90 ? (byte)0 : b).ToArray();
    File.WriteAllBytes(File2(25, SavedDay.Packed), broken);
    Tidied(10, 0, (c, h) =>
    {
        Ok(
            "limits: tells stay when the rest goes",
            Enumerable.Range(11, 19).Where(d => d is not (15 or 16 or 25)).All(d => c[d] == (5, 0)) && c[16] == (20, 0),
            Show(c)
        );
        Ok("limits: newer days are left as they are", Enumerable.Range(0, 11).All(d => c[d] == (5, 15)), Show(c));
        Ok("limits: a day without any is gone", !c.ContainsKey(15) && !File.Exists(File2(15, SavedDay.Packed)));
        Ok("limits: a damaged day isn't touched", File.ReadAllBytes(File2(25, SavedDay.Packed)).SequenceEqual(broken));
        using var day = new SavedDay();
        day.Read(folder, DateTime.Today.AddDays(-12));
        Ok("limits: nor a line it can't read", Encoding.UTF8.GetString(day.Bytes).Contains("something from another version"));
        var index = h.Index("W@W", new Filter { Words = "day 18 line 4" }, false, default);
        Ok(
            "limits: what stays can be searched",
            !index.Untidy && index.Days[DateTime.Today.AddDays(-18)] && index.Days.Count >= 27,
            index.Days.Count
        );
        Ok("limits: and who it was with", h.Tells("W@W", default).ContainsKey(Who));
    });
    File.Delete(File2(25, SavedDay.Packed));
    Tidied(20, 5, (c, _) =>
    {
        Ok(
            "limits: tells can go sooner",
            Enumerable.Range(6, 5).All(d => c[d] == (0, 15)) && Enumerable.Range(0, 6).All(d => c[d] == (5, 15)),
            Show(c)
        );
        Ok("limits: and what is too old for both", c.Keys.Max() == 10 || c.Keys.Where(d => d > 10).All(d => d == 12), Show(c));
    });
    Ok(
        "limits: only the damaged day was reported",
        wrong.TrueForAll(w => w.Contains("damaged") || w.Contains("tidy") || w.Contains("read")),
        string.Join("\n", wrong.Distinct())
    );
    Directory.Delete(dir, true);
}

{
    var all = new List<TabFolder>();
    var tabs = new List<string> { "a", "b", "c", "d", "e" };
    string Show(List<string> t) =>
        string.Join(
            " ",
            TabFolders
                .Rows(t, all)
                .Select(r =>
                    r.IsHead
                        ? $"[{r.Folder!.Name}]"
                        : (
                            r.Folder is null ? ""
                            : r.Hidden ? "-"
                            : "."
                        ) + r.Conv
                )
        );
    var one = TabFolders.Add(all, "One", "b");
    TabFolders.Put(all, one, "d");
    Ok("folders: at the goal of its first tab", Show(tabs) == "a [One] .b .d c e", Show(tabs));
    one.Folded = true;
    Ok("folders: closed, its tabs are hidden", Show(tabs) == "a [One] -b -d c e", Show(tabs));
    Ok("folders: without any of its tabs it isn't shown", Show(["a", "c"]) == "a c", Show(["a", "c"]));
    one.Folded = false;
    TabFolders.Put(all, one, "a", ["b", "d"], 1);
    Ok("folders: into the middle", one.Tabs.SequenceEqual(["b", "a", "d"]), string.Join(" ", one.Tabs));
    TabFolders.Put(all, one, "c", ["d"], 0);
    Ok("folders: next to the ones that can be seen", one.Tabs.SequenceEqual(["b", "a", "c", "d"]), string.Join(" ", one.Tabs));
    var two = TabFolders.Add(all, "Two", "a");
    Ok(
        "folders: a tab is only ever in one",
        all.Count(x => x.Tabs.Contains("a")) == 1 && two.Id != one.Id && TabFolders.Of(all, "a") == two
    );
    TabFolders.Put(all, null, "a");
    TabFolders.Tidy(all);
    Ok("folders: an empty one goes away", all.Count == 1 && all[0] == one);
    one.Tabs = ["b", "d"];
    // Lines of 10 each: a 0, folder 10, b 20, d 30, c 40, e 50.
    TabFolders.Spot At(string conv, float y)
    {
        var rows = TabFolders.Rows(tabs, all);
        var spots = new Dictionary<string, float>();
        var line = 0;
        foreach (var r in rows)
            spots[r.IsHead ? "folder" : r.Conv] = ((r.Hidden ? line - 1 : line++) * 10) + 5;
        return TabFolders.Where(rows, r => spots[r.IsHead ? "folder" : r.Conv], 5, conv, y);
    }

    Ok("folders: dragged onto its name, it goes first", At("a", 12) == new TabFolders.Spot(one, 0, false), At("a", 12));
    Ok("folders: between two", At("e", 27) == new TabFolders.Spot(one, 1, false), At("e", 27));
    Ok("folders: at the end", At("e", 37) == new TabFolders.Spot(one, 2, false), At("e", 37));
    Ok("folders: out again below it", At("d", 42) == new TabFolders.Spot(null, 2, false), At("d", 42));
    Ok("folders: and above it", At("d", 3) == new TabFolders.Spot(null, 0, false), At("d", 3));
    one.Folded = true;
    Ok("folders: a closed one waits until you let go", At("a", 12) is { Closed: true } held && held.Folder == one);
    one.Folded = false;
    TabFolders.Put(all, null, "d");
    var shifted = TabFolders.Move(tabs, all, "d", 0);
    Ok("folders: the others keep their places", Show(shifted) == "d a [One] .b c e", Show(shifted));
    var random = new Random(4);
    var kept = true;
    for (var i = 0; i < 5000 && kept; i++)
    {
        var conv = tabs[random.Next(tabs.Count)];
        if (all.Count < 3 && random.Next(5) == 0)
            TabFolders.Add(all, "N", conv);
        TabFolders.Tidy(all);
        foreach (var x in all)
            x.Folded = random.Next(3) == 0;
        var goal = At2(conv, random.Next(-10, 100));
        var others = TabFolders
            .Rows(tabs, all)
            .Where(r => r.Folder == goal.Folder && r.Folder is not null && !r.IsHead && r.Conv != conv)
            .Select(r => r.Conv)
            .ToList();
        TabFolders.Put(all, goal.Folder, conv, others, goal.Closed ? others.Count : goal.At);
        if (goal.Folder is null)
            tabs = TabFolders.Move(tabs, all, conv, goal.At);
        TabFolders.Tidy(all);
        kept =
            tabs.Order().SequenceEqual(["a", "b", "c", "d", "e"])
            && TabFolders.Rows(tabs, all).Where(r => !r.IsHead).Select(r => r.Conv).Order().SequenceEqual(["a", "b", "c", "d", "e"]);
    }

    TabFolders.Spot At2(string conv, float y)
    {
        var rows = TabFolders.Rows(tabs, all);
        var line = 0;
        var spots = rows.ToDictionary(r => r.IsHead ? r.Folder!.Key() : r.Conv, r => (float)((r.Hidden ? line - 1 : line++) * 10) + 5);
        return TabFolders.Where(rows, r => spots[r.IsHead ? r.Folder!.Key() : r.Conv], 5, conv, y);
    }

    Ok("folders: no tab is ever lost or doubled", kept, Show(tabs));
    foreach (
        var (how, to) in new[]
        {
            (NameStyle.Full, "Juno Farrow"),
            (NameStyle.Surname, "Juno F."),
            (NameStyle.Forename, "J. Farrow"),
            (NameStyle.Initials, "J. F."),
        }
    )
        Ok($"short name: {how}", ShortName.Of("Juno Farrow", how) == to, ShortName.Of("Juno Farrow", how));
    Ok(
        "short name: only for players",
        ShortName.Of("Merchant", NameStyle.Initials) == "Merchant"
            && ShortName.Of("The Old Merchant", NameStyle.Initials) == "The Old Merchant"
    );
}

{
    var root = Path.Combine(Path.GetTempPath(), "murmur-old-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(root, "ChatTwo"));
    Directory.CreateDirectory(Path.Combine(root, "Messenger"));
    var wrong = new List<string>();
    var h = new History(Path.Combine(root, "history"), (e, w) => wrong.Add(w + e.Message));
    var old = new OldChat(root, h, (e, w) => wrong.Add(w + e.Message));
    var me = new OldChat.Me(5, "Wren Halloway", "Gilgamesh") { WorldName = id => id == 63 ? "Phoenix" : "?", Resolve = b => b };
    Ok("import: nothing to offer without the others", !old.Found().Any());
    Ok("import: and nothing goes wrong", old.Run(me, default) == (0, true));
    var day = DateTime.Today.AddDays(-20);
    byte[] Player(string name) =>
        new Dalamud.Game.Text.SeStringHandling.SeString(
            new Dalamud.Game.Text.SeStringHandling.Payloads.PlayerPayload(name, 63),
            new Dalamud.Game.Text.SeStringHandling.Payloads.TextPayload(name),
            Dalamud.Game.Text.SeStringHandling.Payloads.RawPayload.LinkTerminator
        ).Encode();
    var helloTam = Encoding.UTF8.GetBytes("hello Tam");
    ChatTwoFile.Make(
        Path.Combine(root, "ChatTwo", "chat-sqlite.db"),
        [
            (5, day.AddHours(9), 13, Player("Tam Reed"), helloTam, false),
            (5, day.AddHours(10), 10, "Wren Halloway"u8.ToArray(), "mine"u8.ToArray(), false),
            (5, day.AddHours(11), 56, [], "【Towers】"u8.ToArray(), false),
            (5, day.AddHours(12), 41, [], "a hit"u8.ToArray(), false),
            (5, day.AddHours(13), 10, Player("Tam Reed"), "removed"u8.ToArray(), true),
            (6, day.AddHours(14), 10, Player("Tam Reed"), "an alt's"u8.ToArray(), false),
            (5, day.AddDays(1).AddHours(9), 14, Player("Tam Reed"), "before"u8.ToArray(), false),
            (5, day.AddDays(1).AddHours(11), 14, Player("Tam Reed"), "Murmur has this"u8.ToArray(), false),
        ]
    );
    string At(DateTime t) => new DateTimeOffset(t).ToUniversalTime().ToString("yyyy.MM.dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
    File.WriteAllLines(
        Path.Combine(root, "Messenger", "Tam Reed@Phoenix.txt"),
        [
            $"[{At(day.AddDays(-3).AddHours(8))}] From Tam Reed@Phoenix: older: still",
            $"[{At(day.AddDays(-3).AddHours(9))}] From Wren Halloway@Gilgamesh: yes",
            $"[{At(day.AddDays(-2).AddHours(9))}] From Hazel Frost@Gilgamesh: from an alt",
            $"[{At(day.AddDays(-2).AddHours(10))}] From Tam Reed@Phoenix: to the alt",
            "something else",
            $"[{At(day.AddDays(-2).AddHours(11))}] From Wren Halloway@Gilgamesh: ok",
            $"[{At(day.AddHours(9))}] From Tam Reed@Phoenix: hello Tam",
        ]
    );
    ChatMessage Mine(DateTime t, string text) =>
        new()
        {
            Time = t,
            Type = XivChatType.Say,
            Conv = Convs.Near,
            Name = "Tam Reed",
            World = "Phoenix",
            Body = Encoding.UTF8.GetBytes(text),
            Text = text,
        };
    h.Import(me.Character, [Mine(day.AddDays(1).AddHours(10), "first here")]);
    Ok("import: both are found", string.Join(",", old.Found()) == "Chat 2,XIV Messenger");
    var (count, whole) = old.Run(me, default);
    List<ChatMessage> All() =>
        h.Days(me.Character).AsEnumerable().Reverse().SelectMany(d => h.Read(me.Character, d, new Filter())).ToList();
    var all = string.Join(" | ", All().Select(m => m.Text));
    Ok(
        "import: everything older, once and in order",
        all == "older: still | yes | ok | hello Tam | mine | 【Towers】 | before | first here" && (count, whole) == (7, true),
        $"{count} {all}"
    );
    var got = All();
    Ok(
        "import: tells keep who they were with",
        got.Where(m => m.Conv == Convs.Tell("Tam Reed", "Phoenix")).Select(m => m.Mine).SequenceEqual([false, true, true, false]),
        string.Join(" ", got.Select(m => m.Conv))
    );
    Ok("import: and which were yours", got[1].Name == "Wren Halloway" && got[4] is { Mine: true, World: "Gilgamesh" });
    Ok("import: a second time adds nothing", old.Run(me, default) == (0, true) && All().Count == 8, All().Count);
    while (h.TidyOne()) { }
    Ok(
        "import: can be searched",
        h.Index(me.Character, new Filter { Words = "older: still" }, false, default).Days.Count(d => d.Value) == 1 && All().Count == 8
    );
    var only = me with { Id = 6, Name = "Hazel Frost", From = day.AddDays(-2) };
    Ok(
        "import: an alt gets its own, no older than asked",
        old.Run(only, default) == (3, true),
        string.Join(" ", h.Days(only.Character).Count)
    );
    // As newer versions of Chat 2 keep it.
    File.Delete(Path.Combine(root, "ChatTwo", "chat-sqlite.db"));
    ChatTwoFile.Make(
        Path.Combine(root, "ChatTwo", "chat-sqlite.db"),
        [
            (8, day.AddHours(9), 13, PackedTests.Pack(Player("Tam Reed")), PackedTests.Pack("no rush, "u8, "take your time"u8), false),
            (8, day.AddHours(10), 10, PackedTests.Pack("Odile Pemberton"u8), PackedTests.Pack("mine"u8), false),
        ]
    );
    var newer = me with { Id = 8, Name = "Odile Pemberton" };
    Ok("import: the newer Chat 2 too", old.Run(newer, default) is (2, true));
    var pieces = h.Days(newer.Character).AsEnumerable().Reverse().SelectMany(d => h.Read(newer.Character, d, new Filter())).ToList();
    Ok(
        "import: without the lengths of its pieces",
        pieces is [{ Text: "no rush, take your time", Name: "Tam Reed" }, { Text: "mine", Mine: true }],
        string.Join(" | ", pieces.Select(m => $"{m.Name}: {m.Text}"))
    );
    File.WriteAllText(Path.Combine(root, "ChatTwo", "chat-sqlite.db"), "not a database, but something else entirely");
    var broken = me with { Id = 7, Name = "Nell Ashby" };
    Ok(
        "import: a broken database is only that",
        wrong.Count == 0 && old.Run(broken, default) is (0, false) && wrong.Count == 1,
        string.Join("\n", wrong)
    );
    h.Dispose();
    Directory.Delete(root, true);
}

PackedTests.Run(Ok);
SturdyTests.Run(Ok);

{
    var today = new DateTime(2026, 12, 29, 21, 30, 0);
    string Typed(string text, bool until = false) =>
        Period.Read(text, until, today, out var at) ? at?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "open" : "no";
    foreach (var culture in new[] { "en-GB", "en-US", "de-DE", "ja-JP", "th-TH", "fa-IR", "ar-SA" })
    {
        var was = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new(culture);
        Ok(
            $"period: dates as they are written ({culture})",
            Typed("28 Dec") == "2026-12-28 00:00" && Typed("3 May 2024") == "2024-05-03 00:00"
        );
        Ok(
            $"period: with a time ({culture})",
            Typed("28 Dec 20:15") == "2026-12-28 20:15" && Typed("28 Dec 8:15 PM") == "2026-12-28 20:15"
        );
        Ok($"period: the end takes in the day ({culture})", Typed("28 Dec", true) == "2026-12-29 00:00");
        foreach (var (moment, until) in new[] { (today.Date, true), (today.Date, false), (today.AddYears(-2), false) })
        foreach (var clock24 in new[] { true, false })
            Ok(
                $"period: what the box shows reads back ({culture})",
                Typed(Period.Text(moment, until, today, clock24), until)
                    == moment.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            );
        System.Globalization.CultureInfo.CurrentCulture = was;
    }
    foreach (var culture in new[] { "en-GB", "en-US", "de-DE", "ja-JP" })
    {
        var was = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new(culture);
        Ok(
            $"period: numbers only ({culture})",
            Typed("28/12") == "2026-12-28 00:00" && Typed("2024-05-03") == "2024-05-03 00:00",
            Typed("28/12")
        );
        System.Globalization.CultureInfo.CurrentCulture = was;
    }
    Ok("period: a leap day", Typed("29 Feb") == "2024-02-29 00:00", Typed("29 Feb"));
    Ok("period: only a time", Typed("20:00") == "2026-12-29 20:00" && Typed("23:00") == "2026-12-28 23:00");
    Ok(
        "period: words",
        Typed("today") == "2026-12-29 00:00" && Typed("Yesterday 20:00") == "2026-12-28 20:00" && Typed("now") == "2026-12-29 21:30"
    );
    Ok("period: a day still to come was last year", Typed("30 Dec") == "2025-12-30 00:00" && Typed("31 Dec", true) == "2027-01-01 00:00");
    Ok("period: nothing means open", Typed("") == "open" && Typed("now", true) == "open");
    Ok(
        "period: and the rest isn't a date",
        new[] { "soon", "1", "40 Dec", "31/12/9999", "1 Jan 1999" }.All(t => Typed(t) == "no" && Typed(t, true) == "no")
    );
    var hours = new Period { Last = 3 }.At(today);
    Ok(
        "period: the last hours",
        hours.From == today.AddHours(-3)
            && hours.HasDay(today.Date)
            && !hours.HasDay(today.Date.AddDays(-1))
            && !hours.HasTime(today.AddHours(-4))
    );
    Ok(
        "period: the last weeks",
        new Period { Last = 2, Unit = TimeUnit.Weeks }
            .At(today)
            .From == today.AddDays(-14)
    );
    Ok("period: names", new[]
        {
            Period.Day(today),
            Period.Day(today.AddDays(-1)),
            Period.Day(new(2026, 12, 25)),
            Period.Day(new(2025, 12, 1)),
            Period.Days(new(2026, 12, 22), new(2026, 12, 28)),
            new Period(new(2026, 12, 22, 20, 0, 0), null),
            new Period(null, new(2026, 1, 1)),
            new Period { Last = 1, Unit = TimeUnit.Weeks },
            new Period { Last = 3 },
            default,
        }.Select(x => x.Name(today, true)).SequenceEqual(["Today, 29 December", "Yesterday, 28 December", "Friday 25 December", "Monday 1 December 2025", "22 Dec to 28 Dec", "Since 22 Dec 20:00", "Until 31 Dec 2025", "Last week", "Last 3 hours", "All time"]));
}

Console.WriteLine(fails == 0 ? $"All {passes} checks passed" : $"{fails} failed, {passes} passed");
return fails;

static void WriteBmp(string file, int w, byte[] bgra)
{
    var h = bgra.Length / 4 / w;
    using var o = new BinaryWriter(File.Create(file));
    o.Write("BM"u8);
    o.Write(54 + bgra.Length);
    o.Write(0);
    o.Write(54);
    o.Write(40);
    o.Write(w);
    o.Write(-h);
    o.Write((short)1);
    o.Write((short)32);
    o.Write(0);
    o.Write(bgra.Length);
    o.Write(0L);
    o.Write(0L);
    for (var i = 0; i < bgra.Length; i += 4)
    {
        var a = bgra[i + 3];
        for (var c = 0; c < 3; c++)
            o.Write((byte)((bgra[i + c] * a + 40 * (255 - a)) / 255));
        o.Write((byte)255);
    }
}

internal enum Mood
{
    Positive,
    Negative,
    Special,
}

internal enum MoodMods : uint
{
    None,
}

internal enum MoodChain
{
    Dispel,
    HitMaxStacks,
    TimerExpired,
}
