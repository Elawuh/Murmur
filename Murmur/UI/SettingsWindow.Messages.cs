using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private static readonly string[] Lengths = ["Same as the game", "Full name", "Short surname", "Short first name", "Initials"];

    private static readonly (Relation, string)[] Relations =
    [
        (Relation.You, "You"),
        (Relation.Party, "Party"),
        (Relation.Alliance, "Alliance"),
        (Relation.Friend, "Friends"),
        (Relation.Company, "Free Company"),
        (Relation.Other, "Everyone else"),
    ];

    private void NameLength(Configuration c)
    {
        Label("Name length");
        var used = Relations.Select(r => c.NameStyles.GetValueOrDefault(r.Item1)).Distinct().ToList();
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        using var combo = ImRaii.Combo("##length", used.Count == 1 ? Lengths[(int)used[0]] : "Different for each");
        if (!combo)
            return;
        Kind("Everyone", used.Count == 1 ? used[0] : null, [.. Relations.Select(r => r.Item1)]);
        ImGui.Separator();
        foreach (var (relation, who) in Relations)
            Kind(who, c.NameStyles.GetValueOrDefault(relation), [relation]);

        void Kind(string who, NameStyle? now, Relation[] all)
        {
            using var menu = ImRaii.Menu(now is { } n ? $"{who}: {Lengths[(int)n]}###{who}" : $"{who}###{who}");
            if (!menu)
                return;
            for (var i = 0; i < Lengths.Length; i++)
            {
                if (!ImGui.MenuItem(Lengths[i], "", (int?)now == i))
                    continue;
                foreach (var relation in all)
                    if (i == 0)
                        c.NameStyles.Remove(relation);
                    else
                        c.NameStyles[relation] = (NameStyle)i;
                plugin.NameLengths.Refresh();
                plugin.Save();
            }
        }
    }

    private void Messages(Configuration c)
    {
        Section("Names");
        Check("Coloured names", ref c.NameColours);
        if (Looks.Edit(c.EveryName, plugin.Theme, 0, out var look))
            plugin.Restyle();
        if (look)
            plugin.Save();
        if (ImGui.BeginTable("icons", 2))
        {
            Cell("Job icons", ref c.JobIcons, "In party, alliance and battle chat.");
            Cell("Friend icons", ref c.FriendIcon);
            Cell("Free Company icons", ref c.CompanyIcon, "On members of your own, outside its chat.");
            Cell("Sync icons", ref c.SyncIcon, "Your Lightless and PlayerSync pairs.");
            Cell("World icons", ref c.WorldIcon, "On players from other worlds.");
            Cell("World names", ref c.ShowWorlds, "On players from other worlds.");
            Cell("Main character's name on alts", ref c.AltNames, "For characters you've linked.");
            ImGui.EndTable();
        }

        NameLength(c);
        Check("Hide player names", ref c.HideNames, "For screenshots. You can also use /murmur names.");
        if (c.HideNames || c.HideTells)
        {
            using var indent = ImRaii.PushIndent();
            Check("Hide tells too", ref c.HideTells);
        }

        Section("Messages");
        Check("24-hour clock", ref c.Clock24);
        Check("Plugin icons", ref c.PluginTags, "Instead of [Plugin] in front of what a plugin says.");
        Check("Big emoji", ref c.BigEmoji, "When a message is only emoji.");
        Check("Small animations", ref c.Animate, "New messages fade in, and the chat shrinks when you hide it.");
        Check("Combine repeated messages", ref c.CollapseRepeats);
        Check("Combine loot, gil and EXP", ref c.TidyLog, "In the game log. Click one to expand it.");
        Check("Clickable addresses and coordinates", ref c.Places, "Lifestream is needed to travel to an address.");
        Check("Ask before opening links", ref c.AskLinks, "Shows which site it goes to first.");
        Check("Return emote button", ref c.EmoteBack, "Targets the player and does the same emote.");
        if (c.EmoteBack)
        {
            using var indent = ImRaii.PushIndent();
            Check(
                "Silent emotes too",
                ref c.SilentEmotes,
                "Shows a line when someone does an emote to you without a chat message. Only you see it."
            );
        }

        Section("Highlighted words");
        if (ImGui.Checkbox("My first name", ref c.HighlightMyName))
            Changed();
        var remove = -1;
        LongList("words", () =>
        {
            for (var i = 0; i < c.HighlightWords.Count; i++)
            {
                ImGui.PushID(i);
                if (ImGui.SmallButton("Remove"))
                    remove = i;
                ImGui.SameLine();
                ImGui.TextUnformatted(c.HighlightWords[i]);
                ImGui.PopID();
            }
        });

        if (remove >= 0)
        {
            c.HighlightWords.RemoveAt(remove);
            Changed();
        }
        ImGui.SetNextItemWidth(UI.Draw.Px(220));
        var add = ImGui.InputTextWithHint("##word", "Add a word", ref newWord, 60, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        if ((ImGui.Button("Add") || add) && newWord.Trim().Length > 0)
        {
            if (!c.HighlightWords.Contains(newWord.Trim(), StringComparer.OrdinalIgnoreCase))
                c.HighlightWords.Add(newWord.Trim());
            newWord = "";
            Changed();
        }

        void Changed()
        {
            plugin.RefreshHighlights();
            plugin.Save();
        }

        void Cell(string label, ref bool value, string help = "")
        {
            ImGui.TableNextColumn();
            Check(label, ref value, help);
        }
    }
}
