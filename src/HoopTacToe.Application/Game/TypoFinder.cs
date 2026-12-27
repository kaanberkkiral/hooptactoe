using HoopTacToe.Application.Players;

namespace HoopTacToe.Application.Game;

/// <summary>
/// Finds the player name a mistyped name most likely means, by counting typing mistakes: a missing, an extra or a
/// wrong letter and two neighbouring letters in the wrong order are one mistake each (Damerau–Levenshtein distance,
/// optimal string alignment). All names are normalized (<see cref="NameNormalizer"/>).
/// </summary>
internal static class TypoFinder
{
    private const int MinShortFormLetters = 4;
    private const int LettersPerTypo = 5;

    /// <summary>
    /// The single closest name with at most <paramref name="maxTypos"/> mistakes (fewer in short names: one per five
    /// letters, but at least one); null if there is none, or if two names are equally close (<paramref name="ambiguous"/>).
    /// Word order does not matter, and a short first name ("steph curry") counts as one mistake.
    /// </summary>
    public static string? Closest(IEnumerable<string> names, string query, int maxTypos, out bool ambiguous)
    {
        var limit = Math.Clamp(query.Length / LettersPerTypo, 1, Math.Max(1, maxTypos));
        var orders = WordOrders(query);
        string? closest = null;
        var fewest = limit + 1;
        ambiguous = false;

        foreach (var name in names)
        {
            var typos = orders.Min(q => Typos(q, name, limit));
            if (typos < fewest)
            {
                (closest, fewest, ambiguous) = (name, typos, false);
            }
            else if (typos == fewest && typos <= limit)
            {
                ambiguous = true;
            }
        }

        return ambiguous ? null : closest;
    }

    /// <summary>Number of mistakes between two texts, or <paramref name="limit"/> + 1 when there are more than that.</summary>
    internal static int Distance(ReadOnlySpan<char> a, ReadOnlySpan<char> b, int limit)
    {
        var tooMany = limit + 1;
        if (Math.Abs(a.Length - b.Length) > limit)
        {
            return tooMany;
        }

        var width = b.Length + 1;
        Span<int> cells = width <= 64 ? stackalloc int[3 * width] : new int[3 * width];
        var beforeLast = cells[..width];
        var last = cells.Slice(width, width);
        var current = cells[(2 * width)..];
        for (var j = 0; j < width; j++)
        {
            last[j] = j;
        }

        var lastLowest = 0;
        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            var lowest = i;
            for (var j = 1; j < width; j++)
            {
                var typos = Math.Min(Math.Min(last[j], current[j - 1]) + 1, last[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    typos = Math.Min(typos, beforeLast[j - 2] + 1); // two neighbouring letters swapped
                }

                current[j] = typos;
                lowest = Math.Min(lowest, typos);
            }

            if (lowest > limit && lastLowest > limit)
            {
                return tooMany; // later rows can only be higher
            }

            lastLowest = lowest;
            var free = beforeLast;
            beforeLast = last;
            last = current;
            current = free;
        }

        return Math.Min(last[b.Length], tooMany);
    }

    private static int Typos(string query, string name, int limit)
    {
        var typos = Distance(query, name, limit);
        var queryFirst = query.IndexOf(' ', StringComparison.Ordinal);
        var nameFirst = name.IndexOf(' ', StringComparison.Ordinal);
        if (typos > 1 && queryFirst >= MinShortFormLetters && nameFirst > queryFirst
            && name.AsSpan().StartsWith(query.AsSpan(0, queryFirst), StringComparison.Ordinal))
        {
            typos = Math.Min(typos, 1 + Distance(query.AsSpan(queryFirst), name.AsSpan(nameFirst), limit - 1));
        }

        return typos;
    }

    /// <summary>The text itself and its rotations: "james lebron" is also read as "lebron james".</summary>
    private static List<string> WordOrders(string query)
    {
        var words = query.Split(' ');
        return Enumerable.Range(0, Math.Min(words.Length, 3))
            .Select(first => string.Join(' ', words.Skip(first).Concat(words.Take(first))))
            .ToList();
    }
}
