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
        using var combo = ImRaii.Combo("##length", used.Count == 1 ? Lengths[(int)used[0]] : "Mixed");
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
        Section("Text");
        Check("24-hour clock", ref c.Clock24);
        Check("Time in front", ref c.TimeInFront, "Selected and copied with the message.");
        Check("Big emoji", ref c.BigEmoji, "When there's only emoji.");
        Check("Small animations", ref c.Animate);
        Check("Combine repeated messages", ref c.CollapseRepeats);
        Check("Combine loot, gil and EXP", ref c.TidyLog, "Click to expand.");

        Check("Muted message line", ref c.MutedLine, "Click it to show them.");

        Section("Plugin messages");
        Check("Plugin icons", ref c.PluginTags, "Instead of [Plugin].");
        PluginColours(c);

        Section("Links");
        Check("Clickable places", ref c.Places, "Addresses and coordinates. Travel needs Lifestream.");
        Check("Ask before opening links", ref c.AskLinks);

        Section("Emotes and party");
        Check("Return emote button", ref c.EmoteBack);
        Check("Show hidden emotes", ref c.SilentEmotes, "Emotes at you without a chat message.");
        PartyChanges(c);

        Section("Highlighted words");
        Words(c);
    }

    private void NamePart(Configuration c)
    {
        NamesPart(c);
        Section("Name colours");
        ColouredNames(c);
    }

    private void PartyChanges(Configuration c) => Check("Party joins and leaves", ref c.PartyChanges, "In the Party tab.");

    private void NamesPart(Configuration c)
    {
        if (ImGui.BeginTable("icons", 2))
        {
            Cell("Job icons", ref c.JobIcons, "In party, alliance and battle.");
            if (c.JobIcons)
                Cell("Job icons in every chat", ref c.JobIconsAll, "When the job is known.");
            Cell("Friend icons", ref c.FriendIcon);
            Cell("Free Company icons", ref c.CompanyIcon, "On your members, outside FC chat.");
            Cell("Sync icons", ref c.SyncIcon, "On your pairs.");
            Cell("AFK icons", ref c.AwayIcon, "On people near you.");
            Cell("World icons", ref c.WorldIcon, "From other worlds.");
            Cell("World names", ref c.ShowWorlds, "From other worlds.");
            Cell("Main's name on alts", ref c.AltNames, "For linked characters.");
            ImGui.EndTable();
        }

        NameLength(c);
        Check("Names after nicknames", ref c.NameWithNickname, "When off, point at a nickname to see it.", plugin.Restyle);
        TextNicknames(c);
        Check("Hide player names", ref c.HideNames, "Or use /murmur names.");
        if (c.HideNames || c.HideTells)
        {
            using var indent = ImRaii.PushIndent();
            Check("Hide tells too", ref c.HideTells);
        }

        void Cell(string label, ref bool value, string help = "")
        {
            ImGui.TableNextColumn();
            Check(label, ref value, help);
        }
    }

    private void Words(Configuration c)
    {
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
    }
}
