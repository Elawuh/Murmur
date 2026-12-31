using Dalamud.Interface;
using Murmur.Core;
using Murmur.UI;

namespace Murmur.Game;

// Brings a tell back up that you meant to answer later.
public sealed class Reminders(Plugin plugin)
{
    private const double Stays = 30;

    public Func<DateTime> Clock = () => DateTime.Now;

    private List<Reminder> All => plugin.Config.Reminders;

    public Reminder? For(string conv) => All.Find(r => r.Conv == conv && r.Character == plugin.Character);

    public void Set(string conv, TimeSpan? time)
    {
        Drop(conv);
        All.Add(
            new Reminder
            {
                Character = plugin.Character,
                Conv = conv,
                At = time is { } t ? Clock() + t : null,
            }
        );
        plugin.Save();
    }

    public void Forget(string conv)
    {
        if (Drop(conv))
            plugin.Save();
    }

    private bool Drop(string conv) => All.RemoveAll(r => r.Conv == conv && r.Character == plugin.Character) > 0;

    public void Update()
    {
        if (All.Count == 0 || plugin.Character.Length == 0)
            return;
        foreach (var r in All.Where(r => r.Character == plugin.Character && r.IsDue(Clock(), plugin.Window.InDuty())).ToList())
        {
            All.Remove(r);
            plugin.Save();
            if (Convs.ReplyTarget(r.Conv) is not { } who || plugin.IsMuted(r.Conv))
                continue;
            plugin.Store.Reopen(r.Conv, DateTime.Now);
            plugin.Panels.Join(r.Conv);
            plugin.Unnoticed.Remind(r.Conv, Sources.Tells, DateTime.Now);
            plugin.Previews.Ring(
                "remind:" + r.Conv,
                FontAwesomeIcon.Clock,
                () => "You wanted to answer " + (plugin.HidesTells ? "a tell" : Names.Person(who.Name, who.World)),
                Stays,
                () => plugin.Window.Answer(r.Conv)
            );
            if (plugin.Config.FlashTaskbar)
                plugin.FlashGame();
        }
    }
}
