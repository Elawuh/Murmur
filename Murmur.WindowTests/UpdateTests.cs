using System.Net.Http;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    private void TestUpdates()
    {
        var own = UpdateCheck.Own;
        var newer = $"{own.Major}.{own.Minor}.{own.Build + 1}";
        string List(string version, string name = "Murmur", int level = 15) =>
            $$"""[{"InternalName": "Other", "AssemblyVersion": "99.0.0.0"}, {"InternalName": "{{name}}", "AssemblyVersion": "{{version}}", "DalamudApiLevel": {{level}}}]""";

        Ok("updates: finds a newer one", UpdateCheck.Find(List(newer + ".0"), own)?.ToString(3) == newer);
        Ok("updates: not the same one", UpdateCheck.Find(List(own.ToString()), own) is null);
        Ok("updates: not an older one", UpdateCheck.Find(List("0.0.1.0"), own) is null);
        Ok("updates: not another plugin's", UpdateCheck.Find(List("99.0.0.0", "Else"), own) is null);
        Ok("updates: not one for another Dalamud", UpdateCheck.Find(List("99.0.0.0", level: 16), own) is null);
        foreach (var odd in new[] { "", "<html>", "{}", "[1, null]", """[{"InternalName": "Murmur", "AssemblyVersion": "soon"}]""" })
            Ok($"updates: \"{odd}\" is nothing", UpdateCheck.Find(odd, own) is null);
        using var file = new StreamReader(typeof(Murmur.Plugin).Assembly.GetManifestResourceStream("Murmur.repo.json")!);
        var real = file.ReadToEnd();
        Ok(
            "updates: reads the real list",
            UpdateCheck.Find(real, new Version(0, 0, 1)) is { } v && v == own,
            UpdateCheck.Find(real, new Version(0, 0, 1))
        );

        var (fetch, open) = (UpdateCheck.Fetch, Murmur.UI.Draw.OpenUpdates);
        var asked = new List<string>();
        Func<string> answer = () => throw new HttpRequestException("offline");
        UpdateCheck.Fetch = (list, _) =>
        {
            asked.Add(list);
            return Task.FromResult(answer());
        };
        var check = new UpdateCheck("https://example.com/list.json", own);
        var now = DateTime.UtcNow;
        void At(double minutes)
        {
            check.Update(now.AddMinutes(minutes));
            Thread.Sleep(60);
            check.Update(now.AddMinutes(minutes));
        }

        At(0);
        Ok("updates: not right at the start", asked.Count == 0);
        At(2);
        Ok("updates: offline is no trouble", asked.Count == 1 && check.Newer is null);
        answer = () => List(newer + ".0");
        At(100);
        Ok("updates: only every few hours", asked.Count == 1, asked.Count);
        At(190);
        Ok("updates: then it knows", asked.Count == 2 && check.Newer?.ToString(3) == newer, check.Newer);
        Ok("updates: from the list it came from", asked.All(a => a == "https://example.com/list.json"));
        check.Dispose();
        asked.Clear();
        check = new UpdateCheck("DEVPLUGIN", own);
        At(2);
        Ok(
            "updates: a dev plugin asks Murmur's own list",
            asked is [var one] && one.EndsWith("/Murmur/main/repo.json"),
            string.Join(" ", asked)
        );
        check.Dispose();

        var w = plugin.Window;
        var c = plugin.Config;
        w.Open(Convs.Home);
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 60));
        ImGui.SetWindowSize(w.WindowName, new Vector2(420, 440));
        bool Shown() => Paint.Letters().Contains($"Murmur{newer}isout");
        void Newer(string? version) =>
            typeof(UpdateCheck).GetProperty("Newer")!.SetValue(plugin.Updates, version is null ? null : Version.Parse(version + ".0"));
        Frames(3);
        Ok("updates: nothing to say, no note", !Shown());
        Newer(newer);
        Frames(3);
        Ok("updates: a note shows", Shown(), Paint.Letters());
        Shot("99-update");
        var opened = 0;
        Murmur.UI.Draw.OpenUpdates = () => opened++;
        var at = LineOf("Update");
        ClickOn(at.X + 8, at.Y + 9);
        Ok("updates: the button opens the installer", opened == 1 && Shown(), opened);
        c.UpdateNotice = false;
        Frames(3);
        Ok("updates: not when that is off", !Shown());
        c.UpdateNotice = true;
        Frames(3);
        ClickOn(at.X + 74, at.Y + 9);
        Frames(3);
        Ok("updates: the note can be hidden", !Shown() && c.HiddenUpdate == newer, c.HiddenUpdate);
        newer = $"{own.Major}.{own.Minor}.{own.Build + 2}";
        Newer(newer);
        Frames(3);
        Ok("updates: the next version shows again", Shown());
        Newer(null);
        c.HiddenUpdate = "";
        (UpdateCheck.Fetch, Murmur.UI.Draw.OpenUpdates) = (fetch, open);
        Frames(3);
    }
}
