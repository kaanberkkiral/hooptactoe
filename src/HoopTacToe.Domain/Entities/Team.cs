using HoopTacToe.Domain.Common;

namespace HoopTacToe.Domain.Entities;

/// <summary>One of the 30 current NBA franchises.</summary>
public class Team : BaseEntity
{
    /// <summary>Franchise code from data/franchise_mapping.csv (NBA abbreviation), e.g. "BKN". Unique.</summary>
    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;

    /// <summary>Short label shown on the board (NBA abbreviation), e.g. "BKN".</summary>
    public string Abbreviation { get; set; } = null!;

    public ICollection<TeamAlias> Aliases { get; set; } = [];

    public ICollection<PlayerTeam> PlayerTeams { get; set; } = [];
}
