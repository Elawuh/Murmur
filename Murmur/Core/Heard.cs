using System.Globalization;

namespace Murmur.Core;

public readonly record struct Heard(DateTime Last, bool Playing)
{
    public float Strength(DateTime now, double minutes = 5) =>
        Playing ? 1 : 0.75f * (1 - (float)Math.Clamp((now - Last).TotalMinutes / minutes, 0, 1));

    public string Ago(DateTime now)
    {
        var past = now - Last;
        return Playing ? "now"
            : past.TotalMinutes < 1 ? Math.Max(1, (int)past.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s"
            : ((int)past.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min";
    }
}
