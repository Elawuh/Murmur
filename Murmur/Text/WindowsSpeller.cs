using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Murmur.Core;

namespace Murmur.Text;

public sealed class WindowsSpeller : ISpeller
{
    private readonly IFactory factory;
    private IChecker? checker;
    private bool english;

    public IReadOnlyList<string> Languages { get; }

    public WindowsSpeller()
    {
        factory = (IFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC"))!)!;
        Languages = All(factory.SupportedLanguages).Where(l => !l.Contains("-x-")).ToList();
    }

    public string Use(string language)
    {
        Free(ref checker);
        var pick = Languages.Contains(language) ? language : Best(Languages, Preferred());
        english = pick.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        if (pick.Length > 0)
            checker = factory.CreateSpellChecker(pick);
        return pick;
    }

    public static string Best(IReadOnlyList<string> have, IEnumerable<string> want)
    {
        foreach (var w in want)
        {
            if (have.FirstOrDefault(l => l.Equals(w, StringComparison.OrdinalIgnoreCase)) is { } same)
                return same;
            var family = w.Split('-')[0];
            var kin = have.Where(l => l.Split('-')[0].Equals(family, StringComparison.OrdinalIgnoreCase)).ToList();
            if (kin.Count > 0)
                return kin.Find(l => l == "en-US") ?? kin[0];
        }

        return have.Count > 0 ? have[0] : "";
    }

    private static IEnumerable<string> Preferred()
    {
        uint size = 0;
        if (GetUserPreferredUILanguages(8, out _, null, ref size) && size > 0)
        {
            var text = new char[size];
            if (GetUserPreferredUILanguages(8, out _, text, ref size))
                foreach (var l in new string(text).Split('\0', StringSplitOptions.RemoveEmptyEntries))
                    yield return l;
        }

        yield return CultureInfo.InstalledUICulture.Name;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetUserPreferredUILanguages(uint flags, out uint count, [Out] char[]? names, ref uint size);

    public bool IsWrong(string word, out string fix)
    {
        fix = "";
        if (checker is null)
            return false;
        var errors = checker.Check(word);
        try
        {
            if (errors.Next(out var e) != 0 || e is null)
                return false;
            // 2 is "replace it", for typos that can only be one thing.
            if (e is IError { CorrectiveAction: 2 } sure)
                fix = sure.Replacement;
            if (fix.Length == 0 && english)
                fix = AutoFix.InEnglish(word);
            Marshal.ReleaseComObject(e);
            return true;
        }
        finally
        {
            Marshal.ReleaseComObject(errors);
        }
    }

    public IReadOnlyList<string> Suggest(string word) => checker is null ? [] : All(checker.Suggest(word));

    private static List<string> All(IEnumString e)
    {
        var found = new List<string>();
        var one = new string[1];
        try
        {
            while (found.Count < 500 && e.Next(1, one, IntPtr.Zero) == 0)
                found.Add(one[0]);
        }
        finally
        {
            Marshal.ReleaseComObject(e);
        }
        return found;
    }

    private static void Free(ref IChecker? c)
    {
        if (c is not null)
            Marshal.ReleaseComObject(c);
        c = null;
    }

    public void Dispose()
    {
        Free(ref checker);
        Marshal.ReleaseComObject(factory);
    }

    // From Windows' spellcheck.h. Only as much of each as is used, in its order.
    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFactory
    {
        IEnumString SupportedLanguages { get; }
        int IsSupported([MarshalAs(UnmanagedType.LPWStr)] string language);
        IChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string language);
    }

    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IChecker
    {
        string LanguageTag
        {
            [return: MarshalAs(UnmanagedType.LPWStr)]
            get;
        }
        IErrors Check([MarshalAs(UnmanagedType.LPWStr)] string text);
        IEnumString Suggest([MarshalAs(UnmanagedType.LPWStr)] string word);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IErrors
    {
        [PreserveSig]
        int Next([MarshalAs(UnmanagedType.IUnknown)] out object? error);
    }

    [ComImport, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IError
    {
        uint StartIndex { get; }
        uint Length { get; }
        int CorrectiveAction { get; }
        string Replacement
        {
            [return: MarshalAs(UnmanagedType.LPWStr)]
            get;
        }
    }
}
