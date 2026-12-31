namespace ExpandedCore;

/// <summary>
/// The news the host tells everybody is one shared text, "number|words", where the number makes the same words new again.
/// This says what of it a player has not seen yet.
/// </summary>
public sealed class NewsReader
{
    private string _last;
    private bool _looked;

    /// <param name="news">The shared text, null when there was no news yet.</param>
    /// <param name="cameLater">A guest: what was told before the first look happened before this player came.</param>
    /// <returns>The words to show, or null.</returns>
    public string Next(string news, bool cameLater)
    {
        var old = !_looked && cameLater;
        _looked = true;
        if (news == _last)
            return null;
        _last = news;
        var at = news?.IndexOf('|') ?? -1;
        return old || at < 0 || at == news.Length - 1 ? null : news[(at + 1)..];
    }

    public void Reset() => (_last, _looked) = (null, false);
}
