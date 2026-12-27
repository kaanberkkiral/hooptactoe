using System.Globalization;
using System.Text;

namespace HoopTacToe.Application.Players;

/// <summary>
/// Normalizes player names for matching: lower case, no accents, no punctuation, single spaces.
/// "Nikola Jokić" → "nikola jokic", "Shaquille O'Neal" → "shaquille oneal", "Karl-Anthony Towns" → "karl anthony towns".
/// Keep in sync with <c>normalize()</c> in tools/build_person_map.py.
/// </summary>
public static class NameNormalizer
{
    // Letters that Unicode decomposition does not reduce to a base letter.
    private static readonly Dictionary<char, string> Special = new()
    {
        ['ı'] = "i",
        ['ø'] = "o",
        ['ł'] = "l",
        ['đ'] = "d",
        ['æ'] = "ae",
        ['œ'] = "oe",
        ['ß'] = "ss",
    };

    public static string Normalize(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var lower = new StringBuilder(name.Length);
        foreach (var c in name.ToLowerInvariant())
        {
            if (Special.TryGetValue(c, out var replacement))
            {
                lower.Append(replacement);
            }
            else
            {
                lower.Append(c);
            }
        }

        var result = new StringBuilder(lower.Length);
        var pendingSpace = false;
        foreach (var c in lower.ToString().Normalize(NormalizationForm.FormKD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(c) || c == '-')
            {
                pendingSpace = result.Length > 0;
                continue;
            }

            if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                if (pendingSpace)
                {
                    result.Append(' ');
                    pendingSpace = false;
                }

                result.Append(c);
            }
        }

        return result.ToString();
    }
}
