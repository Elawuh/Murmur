using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestRenames()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Hazel = "Hazel Frost";
        var (w, config, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        var other = here == "Excalibur" ? "Gilgamesh" : "Excalibur";
        var (hale, juno) = (Alts.Key(Hale, here), Alts.Key(Juno, here));
        var changes = plugin.NameChanges;
        var next = typeof(NameChanges).GetField("next", Any)!;
        var state = OtherPlugins.State;
        var on = PluginState.Missing;
        List<string> asked = [];
        var newHale = $"{Hale} {GameActions.WorldId(here)}";
        OtherPlugins.State = n => n == NameChanges.PlayerTrack ? on : state(n);
        changes.Ask = (name, world) =>
        {
            asked.Add(name);
            return name == Hale ? newHale : $"{name} {world}";
        };
        void Look(bool later = true)
        {
            if (later)
                config.NamesAsked = default;
            w.Input.Rest();
            Frames(3);
            changes.LoggedIn();
            next.SetValue(changes, default(DateTime));
            for (var i = 0; i < 40; i++)
                changes.Update();
            Frames(4);
        }

        plugin.Store.Clear();
        config.Popouts.Clear();
        plugin.SyncPopouts();
        w.Open(Convs.Home);
        Say(XivChatType.TellIncoming, Hale, "before the move");
        Say(XivChatType.TellIncoming, Juno, "hello");
        config.PeopleColours[hale] = 0xFF112233;
        config.PeopleLooks.Remove(hale);
        plugin.SetNickname(Hale, here, "Frosty");
        plugin.Alts.Link((Juno, here), (Hale, here));
        plugin.Restyle();
        w.Open(Convs.Tell(Hale, here));
        Frames(3);
        w.Input.SetText("not sent yet", 0);
        Look();
        Ok("names: nobody is asked about without PlayerTrack", asked.Count == 0);
        on = PluginState.On;
        config.FollowNames = false;
        Look();
        Ok("names: nor when it's switched off", asked.Count == 0);
        config.FollowNames = true;
        Look();
        Ok("names: each one is asked about once", asked.Order().SequenceEqual([Hale, Juno]), string.Join(",", asked));
        Ok("names: nothing changes for the same answer", config.Renames.Count == 0 && config.PeopleColours.ContainsKey(hale));

        asked.Clear();
        Look(false);
        Ok("names: not again at every login", asked.Count == 0, string.Join(",", asked));
        var (quick, people) = (changes.Ask, config.PeopleColours.ToDictionary());
        foreach (var name in new[] { "Nell Ashby", "Tam Reed", "Rook Tanner", "Corin Bly" })
            config.PeopleColours[Alts.Key(name, here)] = 1;
        changes.Ask = (name, world) =>
        {
            Thread.Sleep(25);
            return quick(name, world);
        };
        Look();
        Ok("names: no more questions when the answers hold up the game", asked.Count == 3, asked.Count);
        changes.Ask = quick;
        config.PeopleColours.Clear();
        foreach (var (who, colour) in people)
            config.PeopleColours[who] = colour;
        asked.Clear();

        newHale = $"{Hazel} {GameActions.WorldId(other)}";
        Look();
        var hazel = Alts.Key(Hazel, other);
        var tell = Convs.Tell(Hazel, other);
        Ok(
            "names: the picked colour moves along",
            config.PeopleColours.GetValueOrDefault(hazel) == 0xFF112233 && !config.PeopleColours.ContainsKey(hale)
        );
        Ok(
            "names: old messages keep that colour",
            plugin.Theme.NameColour(Hale) == 0xFF112233 && plugin.Theme.NameColour(Hazel) == 0xFF112233
        );
        Ok("names: so does the nickname", plugin.Nicknames.Of(Hazel, other) == "Frosty" && plugin.Nicknames.Of(Hale, here) == "");
        plugin.SetNickname(Hazel, other, "");
        Ok("names: links move along", plugin.Alts.Of(Hazel, other)?.Who.Contains(juno) == true && plugin.Alts.Of(Hale, here) is null);
        Ok(
            "names: the tell is theirs now, with what was said",
            w.View == tell
                && plugin.Store.Get(tell) is [{ Text: "before the move" }]
                && !plugin.Store.Tells.Contains(Convs.Tell(Hale, here)),
            w.View
        );
        Ok(
            "names: and what you were writing",
            Text() == "not sent yet" && w.Input.Target is { Name: Hazel } to && to.World == other,
            Text()
        );
        Shot("90-renamed");
        Ok(
            "names: the old one is on their card",
            plugin.About(Hazel, other).Before == $"{Hale} on {here}",
            plugin.About(Hazel, other).Before
        );
        asked.Clear();
        Look();
        Ok("names: the old name isn't asked about again", !asked.Contains(Hale) && asked.Contains(Hazel), string.Join(",", asked));

        Say(XivChatType.Say, Hale, "a different person");
        Frames(3);
        Ok(
            "names: someone new under the old name is someone else",
            plugin.Renames.Now(hale) == hale && plugin.Theme.NameColour(Hale) != 0xFF112233
        );

        config.Popouts.Add(tell);
        plugin.SyncPopouts();
        Frames(4);
        changes.Ask = (name, world) =>
        {
            asked.Add(name);
            return name == Hazel ? newHale : $"{name} {world}";
        };
        newHale = $"{Hale} {GameActions.WorldId(here)}";
        asked.Clear();
        void Later()
        {
            next.SetValue(changes, (DateTime)next.GetValue(changes)! == DateTime.MaxValue ? DateTime.MaxValue : default(DateTime));
            for (var i = 0; i < 10; i++)
                changes.Update();
            Frames(4);
        }
        Later();
        Ok("names: after the login nobody is asked about again", asked.Count == 0, string.Join(",", asked));
        Say(XivChatType.Notice, "", "[PlayerTrack] Corin BlyExcalibur 》 Nell AshbyExcalibur");
        Say(XivChatType.Notice, "", $"{Hazel} is nearby");
        Later();
        Ok("names: not for strangers or other notices either", asked.Count == 0, string.Join(",", asked));
        Say(XivChatType.Notice, "", $"[PlayerTrack] {Hazel}{other} 》 {Hale}{here}");
        Ok("names: an alert waits a moment", asked.Count == 0);
        Later();
        Ok("names: then only that person is asked about", asked is [Hazel], string.Join(",", asked));
        Ok(
            "names: a popout stays where it is under the new name",
            config.Popouts is [var pop] && pop == Convs.Tell(Hale, here) && config.Docks.Exists(d => d.Find(pop) is not null),
            string.Join(",", config.Popouts)
        );
        Ok("names: and back to an old name works", plugin.Renames.Now(hazel) == hale && config.PeopleColours.ContainsKey(hale));
        changes.Ask = (_, _) => throw new InvalidOperationException("not there");
        Look();
        Ok("names: no answer changes nothing", config.PeopleColours.ContainsKey(hale));

        changes.Ask = (name, world) => $"{name} {world}";
        OtherPlugins.State = state;
        config.PeopleColours.Clear();
        config.Alts.Clear();
        config.Renames.Clear();
        plugin.Alts.Changed();
        plugin.Restyle();
        config.Popouts.Clear();
        plugin.SyncPopouts();
        w.Open(Convs.Home);
        Clear();
        Frames(3);
    }
}
