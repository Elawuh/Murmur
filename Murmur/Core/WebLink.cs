namespace Murmur.Core;

// Where a link really goes, for the question asked before it is opened.
public readonly record struct WebLink(string Site, string Warning)
{
    public static WebLink Read(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.IdnHost.Length == 0)
            return new("", "This isn't a proper web address.");
        var site = u.IdnHost.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.IdnHost[4..] : u.IdnHost;
        return new(
            site,
            u.UserInfo.Length > 0 ? "The part before the @ isn't the site it goes to."
                : site.Contains("xn--", StringComparison.OrdinalIgnoreCase) ? "It has unusual letters that can pass for others."
                : ""
        );
    }
}
