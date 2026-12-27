using HoopTacToe.Domain.Common;

namespace HoopTacToe.Domain.Entities;

/// <summary>
/// A banned account. The account itself is anonymized, so the e-mail address is kept only as a keyed hash: enough to
/// refuse a new registration with it, not enough to read it back (KVKK).
/// </summary>
public class Ban : BaseEntity
{
    public int UserId { get; set; }

    /// <summary>User name at the time of the ban, for the administrators' list.</summary>
    public required string UserName { get; set; }

    public required string EmailHash { get; set; }

    public string? Reason { get; set; }

    public int BannedByUserId { get; set; }
}
