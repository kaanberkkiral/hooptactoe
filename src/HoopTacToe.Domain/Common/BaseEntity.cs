namespace HoopTacToe.Domain.Common;

/// <summary>
/// Base class of every persisted entity except the Identity user.
/// Timestamps are set by the persistence layer; <see cref="DeletedAt"/> marks a soft-deleted row.
/// </summary>
public abstract class BaseEntity
{
    public int Id { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public bool IsDeleted => DeletedAt.HasValue;
}
