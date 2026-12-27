using HoopTacToe.Domain.Common;

namespace HoopTacToe.Domain.Entities;

/// <summary>An NBA/BAA player imported from the Basketball-Reference based dataset.</summary>
public class Player : BaseEntity
{
    /// <summary>Basketball-Reference player id, e.g. "jamesle01". Unique.</summary>
    public string BbrefId { get; set; } = null!;

    /// <summary>NBA.com person id, used for the headshot photo.</summary>
    public int? NbaPersonId { get; set; }

    public string FullName { get; set; } = null!;

    /// <summary>Lower-case name without accents and punctuation, used for matching.</summary>
    public string NormalizedName { get; set; } = null!;

    /// <summary>NBA CDN headshot, or a Wikimedia Commons photo when the CDN has none.</summary>
    public string? PhotoUrl { get; set; }

    /// <summary>Photo author; set for Commons photos only (their licenses require attribution).</summary>
    public string? PhotoAuthor { get; set; }

    /// <summary>License short name of a Commons photo, e.g. "CC BY-SA 4.0" or "Public domain".</summary>
    public string? PhotoLicense { get; set; }

    /// <summary>License deed URL of a Commons photo; empty for public-domain files.</summary>
    public string? PhotoLicenseUrl { get; set; }

    /// <summary>Commons file page of the photo (full license and history).</summary>
    public string? PhotoSourceUrl { get; set; }

    public int FromYear { get; set; }

    public int ToYear { get; set; }

    /// <summary>Career regular-season games.</summary>
    public int CareerGames { get; set; }

    public bool IsAllStar { get; set; }

    /// <summary>All-Star at least once or enough career games; Easy mode targets come from these players.</summary>
    public bool IsWellKnown { get; set; }

    public ICollection<PlayerTeam> PlayerTeams { get; set; } = [];
}
