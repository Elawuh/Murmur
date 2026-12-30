using Dalamud.Game.Text;
using Lumina.Excel.Sheets;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestJobsElsewhere()
    {
        const string Juno = "Juno Farrow",
            Miri = "Miri Ashdown";
        var (c, w, jobs, home) = (plugin.Config, plugin.Window, plugin.Jobs, plugin.HomeWorld);
        var (view, read) = (w.View, jobs.Read);
        byte[] list = [24, 21, 42, 37];
        jobs.Read = () => [("Hale Winter", home, list[0]), (Juno, home, list[1]), (Miri, home, list[2]), ("Wren Halloway", home, list[3])];
        jobs.Refresh();
        plugin.Store.Clear();
        plugin.Previews.Drop(_ => true);
        plugin.Restyle();
        const string Far = "Nell Ashby";

        var wrong = Svc
            .Data.GetExcelSheet<ClassJob>()
            .Where(j => j.RowId > 0 && j.Name.ExtractText().Length > 0)
            .Where(j =>
                JobNames.Role((byte)j.RowId)
                != j.Role switch
                {
                    1 => JobRole.Tank,
                    4 => JobRole.Healer,
                    2 or 3 => JobRole.Damage,
                    _ => j.RowId < 16 ? JobRole.Crafter : JobRole.Gatherer,
                }
            )
            .Select(j => j.Name.ExtractText())
            .ToList();
        Ok("jobs: the role of each", wrong.Count == 0, string.Join(", ", wrong));

        w.Open(Convs.Near);
        Frames(2);
        Say(XivChatType.Say, Juno, "elsewhere");
        Frames(3);
        var line = plugin.Store.Get(Convs.Near)[^1];
        string Drawn() => System.Text.Encoding.UTF8.GetString(LastDrawn());
        var icon = new Lumina.Text.SeStringBuilder().AppendIcon(JobNames.Icon(list[1])).ToArray();
        bool Has() => LastDrawn().AsSpan().IndexOf(icon) >= 0;
        Ok("jobs: no icon in say at first", line.Job == list[1] && !Has(), Drawn());
        c.JobIconsAll = true;
        plugin.Save();
        Frames(3);
        Ok("jobs: with the option there is", Has(), Drawn());
        Shot("30d-jobs-everywhere");

        jobs.ReadFar = () => [(Far, home, 28), (Juno, home, 1)];
        jobs.Refresh();
        Ok("jobs: member lists only when wanted", jobs.Names.Of(Far, home) == 0);
        jobs.Clear();
        jobs.Refresh(true);
        Ok("jobs: someone far away from a member list", jobs.Names.Of(Far, home) == 28);
        Ok("jobs: who is here is known better", jobs.Names.Of(Juno, home) == list[1]);
        Ok("jobs: far ones aren't looked for in battle text", !jobs.Names.All.Contains(Far));

        var t = plugin.Theme;
        Ok("jobs: usual name colours at first", Paint.InkOf("JunoFarrow") == t.NameColour(Juno));
        c.JobColours = true;
        plugin.Save();
        Frames(3);
        Ok(
            "jobs: a name in the colour of its job",
            Paint.InkOf("JunoFarrow") == t.RoleColour(JobRole.Tank) && t.RoleColour(JobRole.Tank) != t.NameColour(Juno),
            $"{Paint.InkOf("JunoFarrow"):x8}"
        );
        Ok("jobs: a stranger keeps theirs", t.NameColour("Rook Tanner", null, 0) == t.NameColour("Rook Tanner"));
        c.NameStrength = 50;
        plugin.Restyle();
        Frames(3);
        Ok("jobs: at half strength", Paint.InkOf("JunoFarrow") == Theme.Mix(t.Ink, t.RoleColour(JobRole.Tank), 0.5f));
        c.NameStrength = 0;
        plugin.Restyle();
        Frames(3);
        Ok("jobs: like the text at 0", Paint.InkOf("JunoFarrow") == Paint.InkOf("elsewhere"));
        c.NameStrength = 100;
        c.Colours[Theme.Key(JobRole.Tank)] = 0xFF30F0F0;
        plugin.Restyle();
        Frames(3);
        Ok("jobs: a role's own colour", Paint.InkOf("JunoFarrow") == 0xFF30F0F0);
        c.PeopleColours[$"{Juno}@{home}"] = 0xFF2040FF;
        plugin.Restyle();
        Frames(3);
        Ok("jobs: a picked name colour stays", Paint.InkOf("JunoFarrow") == 0xFF2040FF, $"{Paint.InkOf("JunoFarrow"):x8}");
        c.PeopleColours.Remove($"{Juno}@{home}");
        c.Colours.Remove(Theme.Key(JobRole.Tank));
        plugin.Restyle();

        var pale = (
            from th in Theme.All
            from role in Enum.GetValues<JobRole>()
            where role != JobRole.None && Theme.Contrast(th.RoleColour(role), th.Bg) < 4.5
            select $"{th.Name} {role} {Theme.Contrast(th.RoleColour(role), th.Bg):0.0}"
        ).ToList();
        Ok("jobs: colours can be read in every theme", pale.Count == 0, string.Join(", ", pale));

        list[2] = 8;
        list[3] = 24;
        jobs.Refresh(true);
        Say(XivChatType.Say, Miri, "new boots, anyone?");
        Say(XivChatType.Say, "Wren Halloway", "me please");
        Say(XivChatType.Say, Far, "same here");
        Frames(3);
        Shot("30e-job-colours");
        SettingsPage("Colours", true);
        Shot("30f-job-settings");
        Ok("jobs: a colour for each role in the settings", Paint.Letters().Contains("Gatherers"));
        plugin.Settings.IsOpen = false;
        (c.JobColours, c.JobIconsAll) = (false, false);
        (jobs.Read, jobs.ReadFar) = (read, () => []);
        jobs.Clear();
        plugin.Store.Clear();
        plugin.Save();
        w.Open(view);
        Frames(3);
    }

    // The newest message in the main window as it's drawn, with its name.
    private byte[] LastDrawn()
    {
        var stream = plugin.Window.GetType().GetField("stream", Any)!.GetValue(plugin.Window)!;
        var block = ((System.Collections.IList)stream.GetType().GetField("blocks", Any)!.GetValue(stream)!)[^1]!;
        byte[] Of(object? line) => line is null ? [] : (byte[])line.GetType().GetProperty("Bytes", Any)!.GetValue(line)!;
        var lines = (System.Collections.IList)block.GetType().GetField("Lines", Any)!.GetValue(block)!;
        return [.. Of(block.GetType().GetField("Head", Any)!.GetValue(block)), .. Of(lines[0])];
    }
}
