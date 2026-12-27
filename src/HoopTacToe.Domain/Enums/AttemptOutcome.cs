namespace HoopTacToe.Domain.Enums;

/// <summary>Server verdict for one submitted answer.</summary>
public enum AttemptOutcome : byte
{
    Correct = 1,
    Wrong = 2,

    /// <summary>Hard mode: the typed text matches several players equally well.</summary>
    Ambiguous = 3,

    /// <summary>Received after the cell was already resolved (another answer was first, or the deadline passed).</summary>
    Late = 4,
}
