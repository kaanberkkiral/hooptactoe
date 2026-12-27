namespace HoopTacToe.Application.Abstractions.Data;

/// <summary>
/// A player as an external source reports him today. <paramref name="SourceId"/> is the source's own id;
/// <paramref name="NbaPersonId"/> is known only for sources built from NBA.com data.
/// </summary>
public sealed record SourcePlayer(string SourceId, string FirstName, string LastName, string? TeamAbbreviation, int? NbaPersonId, int? DraftYear)
{
    public string FullName => $"{FirstName} {LastName}".Trim();
}

/// <summary>Players from a source. <paramref name="CurrentRosterOnly"/>: every listed player plays this season.</summary>
public sealed record SourceRoster(string Source, bool CurrentRosterOnly, IReadOnlyList<SourcePlayer> Players);

/// <summary>Current-season NBA data (BALLDONTLIE API, or a CSV made with nba_api). Only the sync service calls it.</summary>
public interface INbaDataProvider
{
    /// <summary>All players the source knows with their current team; throws if the source keeps failing.</summary>
    Task<SourceRoster> GetPlayersAsync(CancellationToken cancellationToken = default);
}
