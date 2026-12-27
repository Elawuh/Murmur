using System.Collections.Concurrent;
using Murmur.Core;

namespace Murmur.Text;

public sealed class Spelling : IDisposable
{
    private readonly Func<ISpeller> make;
    private readonly Func<IEnumerable<string>> gameWords;
    private readonly Action<Exception> fail;
    private readonly ConcurrentDictionary<string, (bool Wrong, string Fix)> wrong = [];
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> suggestions = [];
    private readonly BlockingCollection<(string Word, char Kind)> queue = [];
    private readonly HashSet<string> asked = [];
    private volatile HashSet<string> known = [];
    private Thread? worker;
    private volatile bool broken;
    private volatile IReadOnlyList<string> languages = [];
    private volatile string language = "";
    private volatile int stamp;
    private string text = "";
    private int textStamp = -1;
    private List<SpellText.Word> found = [];
    public Func<IEnumerable<string>> OwnWords = () => [];
    private HashSet<string> own = [];

    public bool Broken => broken;

    public IReadOnlyList<string> Languages => languages;

    public string Language => language;

    public Spelling(Func<ISpeller> make, Func<IEnumerable<string>> gameWords, Action<Exception> fail)
    {
        this.make = make;
        this.gameWords = gameWords;
        this.fail = fail;
    }

    public void Use(string wanted)
    {
        if (broken)
            return;
        asked.Clear();
        queue.Add((wanted, 'L'));
        if (worker is not null)
            return;
        worker = new Thread(Run) { IsBackground = true, Name = "Murmur spelling" };
        worker.Start();
    }

    public void Refresh()
    {
        var now = OwnWords().SelectMany(SpellText.Split).ToHashSet();
        if (now.SetEquals(own))
            return;
        own = now;
        textStamp = -1;
    }

    public IReadOnlyList<SpellText.Word> Find(string s)
    {
        if (worker is null || broken)
            return [];
        var at = stamp;
        if (s == text && at == textStamp)
            return found;
        (text, textStamp) = (s, at);
        found = SpellText.Words(s).Where(w => IsWrong(w.Text)).ToList();
        return found;
    }

    private bool IsWrong(string word)
    {
        foreach (var f in SpellText.Forms(word))
            if (own.Contains(f) || known.Contains(f))
                return false;
        if (wrong.TryGetValue(word, out var w))
            return w.Wrong;
        if (asked.Add(word))
            queue.Add((word, 'C'));
        return false;
    }

    public string? Fix(string word)
    {
        if (worker is null || broken)
            return "";
        if (IsWrong(word))
            return wrong.GetValueOrDefault(word).Fix ?? "";
        return wrong.ContainsKey(word) || !asked.Contains(word) ? "" : null;
    }

    public IReadOnlyList<string>? Suggest(string word)
    {
        if (suggestions.TryGetValue(word, out var s))
            return s;
        if (asked.Add("?" + word))
            queue.Add((word, 'S'));
        return null;
    }

    private void Run()
    {
        ISpeller? speller = null;
        try
        {
            speller = make();
            languages = speller.Languages;
            foreach (var (word, kind) in queue.GetConsumingEnumerable())
            {
                switch (kind)
                {
                    case 'L':
                        language = speller.Use(word);
                        wrong.Clear();
                        suggestions.Clear();
                        if (known.Count == 0)
                        {
                            try
                            {
                                known = gameWords().SelectMany(SpellText.Split).Where(w => w.Length > 3).ToHashSet();
                            }
                            catch (Exception e)
                            {
                                fail(e);
                            }
                        }

                        break;
                    case 'C':
                        wrong[word] = (speller.IsWrong(word.Replace('’', '\''), out var fix), fix);
                        break;
                    case 'S':
                        suggestions[word] = speller.Suggest(word.Replace('’', '\'')).Take(6).ToList();
                        break;
                }

                stamp++;
            }
        }
        catch (Exception e)
        {
            broken = true;
            fail(e);
        }
        finally
        {
            try
            {
                speller?.Dispose();
            }
            catch (Exception e)
            {
                fail(e);
            }
        }
    }

    public void Dispose()
    {
        queue.CompleteAdding();
        // It has to be gone before the plugin's code is.
        worker?.Join(2000);
    }
}
