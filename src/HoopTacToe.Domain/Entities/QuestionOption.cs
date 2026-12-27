using HoopTacToe.Domain.Common;

namespace HoopTacToe.Domain.Entities;

/// <summary>A multiple-choice option shown for a cell (4 in Easy, 5 in Medium).</summary>
public class QuestionOption : BaseEntity
{
    public int CellId { get; set; }

    public Cell Cell { get; set; } = null!;

    public int PlayerId { get; set; }

    public Player Player { get; set; } = null!;

    /// <summary>Option letter, 'A'–'E'.</summary>
    public char OptionKey { get; set; }

    public bool IsCorrect { get; set; }
}
