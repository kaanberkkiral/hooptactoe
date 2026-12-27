using FuzzySharp;
using FuzzySharp.PreProcess;
using HoopTacToe.Application.Abstractions;

namespace HoopTacToe.Infrastructure.Matching;

/// <summary>
/// FuzzySharp token-sort ratio: words are sorted before a Levenshtein ratio of the whole strings, so
/// "james lebron" equals "lebron james" and typos cost little, while a surname alone stays far below a full name.
/// Inputs are already normalized, so FuzzySharp's own pre-processing is off.
/// </summary>
internal sealed class FuzzyNameMatcher : INameMatcher
{
    public int Score(string normalizedQuery, string normalizedName) =>
        Fuzz.TokenSortRatio(normalizedQuery, normalizedName, PreprocessMode.None);
}
