namespace Murmur.Text;

public interface ISpeller : IDisposable
{
    IReadOnlyList<string> Languages { get; }
    string Use(string language);
    bool IsWrong(string word, out string fix);
    IReadOnlyList<string> Suggest(string word);
}
