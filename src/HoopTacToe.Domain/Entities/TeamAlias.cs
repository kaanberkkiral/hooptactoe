using HoopTacToe.Domain.Common;

namespace HoopTacToe.Domain.Entities;

/// <summary>A historical Basketball-Reference team code mapped to a current franchise (e.g. SEA → OKC).</summary>
public class TeamAlias : BaseEntity
{
    public int TeamId { get; set; }

    public Team Team { get; set; } = null!;

    public string BbrefCode { get; set; } = null!;

    public string HistoricalName { get; set; } = null!;

    /// <summary>First season the code was used (season end year, e.g. 2008 for 2007-08).</summary>
    public int? FromSeason { get; set; }

    /// <summary>Last season the code was used (season end year).</summary>
    public int? ToSeason { get; set; }
}
