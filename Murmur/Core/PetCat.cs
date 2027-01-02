namespace Murmur.Core;

// A cat on a line: what it does next, where it is and how that looks. Without drawing, so that it can be tried for hours at once.
public sealed class PetCat(Random? luck = null)
{
    public enum Act
    {
        Sit,
        Walk,
        Wash,
        Paw,
        Stretch,
        Nap,
        Run,
        Hop,
        Chase,
    }

    public const string Longest = "~~===^.^=",
        Mouse = "<:3)~",
        LongestSign = " purr",
        Heart = "♥";

    private const float PettedAfter = 0.8f;

    private readonly Random luck = luck ?? new Random();
    private float time,
        length = 3,
        to,
        petted,
        signFor,
        speaks,
        sinceTyping = 60;
    private string sign = "",
        says = "";

    public Act Doing { get; private set; } = Act.Sit;
    public float X { get; private set; }
    public bool Left { get; private set; }

    // Where the mouse is that it runs after.
    public float? Prey { get; private set; }

    // How high it is in a jump, from 0 to 1.
    public float Up => Doing == Act.Hop ? MathF.Abs(MathF.Sin(time * MathF.PI / 0.45f)) : 0;

    private bool Asleep => Doing == Act.Nap && petted == 0;

    private bool Blinks => time % 3.4f is > 3.2f;

    // Beside it: what it dreams, says or noticed.
    public string Sign =>
        speaks > 0 ? ""
        : signFor > 0 ? " " + sign
        : petted > PettedAfter ? LongestSign
        : Asleep
            ? ((int)(time * 0.8f) % 3) switch
            {
                0 => "",
                1 => " z",
                _ => " zz",
            }
        : "";

    public string Looks
    {
        get
        {
            var tail = Asleep || (int)(time * (Doing is Act.Run or Act.Chase ? 8 : 3)) % 2 == 0 ? "~" : "-";
            var face =
                speaks > 0 ? "^o^"
                : signFor > 0 ? (sign == Heart ? "^w^" : "o.o")
                : petted > PettedAfter ? "^w^"
                : petted > 0 ? "^o^"
                : Doing switch
                {
                    Act.Nap => "^-^",
                    Act.Stretch => "^-^",
                    Act.Wash when (int)(time * 2.5f) % 2 == 0 => "^q^",
                    Act.Run or Act.Chase or Act.Paw => "^o^",
                    _ when Blinks => "-.-",
                    _ => "^.^",
                };
            var body = "=";
            if (petted == 0 && Doing == Act.Stretch)
                body = new string('=', 1 + (int)MathF.Round(MathF.Sin(Math.Min(1, time / length) * MathF.PI) * 2));
            if (petted == 0 && Doing == Act.Run)
                tail = "~" + tail;
            var paw =
                petted > 0 || Doing != Act.Paw ? ""
                : (int)(time * 4) % 2 == 0 ? (Left ? "\\" : "/")
                : ",";
            return Left ? $"{paw}={face}{body}{Turned(tail)}" : $"{tail}{body}{face}={paw}";
        }
    }

    private static string Turned(string tail) => new([.. tail.Reverse()]);

    // What is in its speech bubble.
    public string Says => speaks > 0 ? says : "";

    // Most of the time it only likes it.
    public void Click()
    {
        if (luck.Next(5) > 1)
        {
            speaks = 0;
            Sees(Heart);
            return;
        }

        says = luck.Next(4) switch
        {
            0 => "mrrp",
            1 => "mew",
            _ => "nya~",
        };
        (speaks, signFor) = (2.2f, 0);
    }

    public void Appear(float x)
    {
        (X, speaks, signFor) = (x, 0, 0);
        Start(Act.Sit, 2);
    }

    // A hand on it. It stays where it is, and purrs after a while.
    public void Pet(float seconds)
    {
        petted += seconds;
        if (Doing is Act.Run or Act.Chase or Act.Hop)
            Start(Act.Sit, 2);
    }

    // "!" for something that came in, a heart for something that went out.
    public void Sees(string what)
    {
        (sign, signFor) = (what, 2.5f);
        if (Doing is Act.Nap or Act.Walk && what == "!")
            Start(Act.Sit, 3);
    }

    // At what is being written, once when someone begins.
    public void SeesTyping()
    {
        if (sinceTyping > 12 && Doing is not (Act.Nap or Act.Run or Act.Chase))
            Start(Act.Paw, 3.5f);
        sinceTyping = 0;
    }

    // Both in letters' widths of the same size: the room for its left side, and how far it walks in a second.
    public void Step(float seconds, float room, float pace, bool hand)
    {
        room = Math.Max(1, room);
        X = Math.Clamp(X, 0, room);
        signFor = Math.Max(0, signFor - seconds);
        speaks = Math.Max(0, speaks - seconds);
        sinceTyping += seconds;
        if (hand)
        {
            Pet(seconds);
            return;
        }

        petted = 0;
        time += seconds;
        if (Doing is Act.Walk or Act.Run or Act.Chase)
        {
            Move(seconds * pace * (Doing == Act.Walk ? 1 : 3.4f), room);
            return;
        }

        if (time >= length)
            Next(room);
    }

    private void Move(float far, float room)
    {
        to = Math.Clamp(to, 0, room);
        if (Prey is { } prey)
            Prey = prey + (far * (Left ? -1.25f : 1.25f));
        X = Left ? Math.Max(to, X - far) : Math.Min(to, X + far);
        if (X != to)
            return;
        var lost = Doing == Act.Chase;
        Prey = null;
        if (lost)
        {
            Start(Act.Sit, 3);
            (sign, signFor) = ("?", 2.5f);
        }
        else if (Doing == Act.Run && luck.Next(3) > 0)
            Go(Act.Run, room);
        else
            Rest();
    }

    private void Next(float room)
    {
        if (Doing == Act.Nap)
            Start(Act.Stretch, 2.2f);
        else if (Doing is Act.Sit or Act.Wash or Act.Paw or Act.Stretch or Act.Hop)
            Go(
                luck.Next(20) switch
                {
                    0 => Act.Run,
                    1 or 2 => Act.Chase,
                    _ => Act.Walk,
                },
                room
            );
    }

    private void Rest()
    {
        switch (luck.Next(10))
        {
            case < 3:
                Start(Act.Nap, 20 + luck.Next(25));
                break;
            case < 5:
                Start(Act.Wash, 4 + luck.Next(4));
                break;
            case 5:
                Start(Act.Hop, 0.9f);
                break;
            case 6:
                Start(Act.Paw, 3);
                break;
            case 7:
                Start(Act.Stretch, 2.2f);
                break;
            default:
                Start(Act.Sit, 5 + luck.Next(8));
                break;
        }
    }

    // To somewhere that is worth the walk. Mice only run to the side there is no wall behind them, so out of sight.
    private void Go(Act how, float room)
    {
        Left = X > room / 2;
        to = Left ? luck.NextSingle() * room * 0.35f : room - (luck.NextSingle() * room * 0.35f);
        if (how == Act.Chase)
        {
            // Only the end to the left is open, and the one way a mouse looks.
            if (!Left)
                how = Act.Walk;
            else
            {
                to = 0;
                Prey = X - (room * 0.12f);
            }
        }

        Start(how, 0);
    }

    private void Start(Act what, float seconds)
    {
        (Doing, time, length) = (what, 0, seconds);
        if (what != Act.Chase)
            Prey = null;
    }
}
