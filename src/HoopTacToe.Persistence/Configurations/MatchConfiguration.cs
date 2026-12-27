using HoopTacToe.Domain.Entities;
using HoopTacToe.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HoopTacToe.Persistence.Configurations;

// Delete rules: a match cascades to its participants, board and cells; every other path is NoAction,
// because SQL Server rejects multiple cascade paths (Match → Participant → Attempt and Match → Cell → Attempt).

internal sealed class MatchConfiguration : BaseEntityConfiguration<Match>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Match> builder)
    {
        builder.HasOne(m => m.FirstPickerParticipant)
            .WithMany()
            .HasForeignKey(m => m.FirstPickerParticipantId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(m => m.Status);
    }
}

internal sealed class MatchParticipantConfiguration : BaseEntityConfiguration<MatchParticipant>
{
    protected override void ConfigureEntity(EntityTypeBuilder<MatchParticipant> builder)
    {
        builder.HasOne(p => p.Match)
            .WithMany(m => m.Participants)
            .HasForeignKey(p => p.MatchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(p => new { p.MatchId, p.UserId }).IsUnique();
        builder.HasIndex(p => new { p.MatchId, p.Mark }).IsUnique();
        builder.HasIndex(p => p.UserId);
    }
}

internal sealed class BoardTeamConfiguration : BaseEntityConfiguration<BoardTeam>
{
    protected override void ConfigureEntity(EntityTypeBuilder<BoardTeam> builder)
    {
        builder.HasOne(b => b.Match)
            .WithMany(m => m.BoardTeams)
            .HasForeignKey(b => b.MatchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(b => b.Team)
            .WithMany()
            .HasForeignKey(b => b.TeamId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(b => new { b.MatchId, b.Axis, b.Position }).IsUnique();

        builder.ToTable(t => t.HasCheckConstraint("CK_BoardTeams_Position", "[Position] BETWEEN 0 AND 2"));
    }
}

internal sealed class CellConfiguration : BaseEntityConfiguration<Cell>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Cell> builder)
    {
        builder.HasOne(c => c.Match)
            .WithMany(m => m.Cells)
            .HasForeignKey(c => c.MatchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(c => c.TargetPlayer)
            .WithMany()
            .HasForeignKey(c => c.TargetPlayerId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(c => c.PickedByParticipant)
            .WithMany()
            .HasForeignKey(c => c.PickedByParticipantId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(c => c.ClaimedByParticipant)
            .WithMany()
            .HasForeignKey(c => c.ClaimedByParticipantId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(c => new { c.MatchId, c.Row, c.Col }).IsUnique();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Cells_Row", "[Row] BETWEEN 0 AND 2");
            t.HasCheckConstraint("CK_Cells_Col", "[Col] BETWEEN 0 AND 2");
        });
    }
}

internal sealed class QuestionOptionConfiguration : BaseEntityConfiguration<QuestionOption>
{
    protected override void ConfigureEntity(EntityTypeBuilder<QuestionOption> builder)
    {
        builder.Property(o => o.OptionKey).HasColumnType("char(1)");

        builder.HasOne(o => o.Cell)
            .WithMany(c => c.Options)
            .HasForeignKey(o => o.CellId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(o => o.Player)
            .WithMany()
            .HasForeignKey(o => o.PlayerId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(o => new { o.CellId, o.OptionKey }).IsUnique();

        builder.ToTable(t => t.HasCheckConstraint("CK_QuestionOptions_OptionKey", "[OptionKey] BETWEEN 'A' AND 'E'"));
    }
}

internal sealed class AnswerAttemptConfiguration : BaseEntityConfiguration<AnswerAttempt>
{
    protected override void ConfigureEntity(EntityTypeBuilder<AnswerAttempt> builder)
    {
        builder.Property(a => a.SubmittedText).HasMaxLength(128);

        builder.HasOne(a => a.Cell)
            .WithMany(c => c.AnswerAttempts)
            .HasForeignKey(a => a.CellId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(a => a.Participant)
            .WithMany(p => p.AnswerAttempts)
            .HasForeignKey(a => a.ParticipantId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(a => a.SelectedPlayer)
            .WithMany()
            .HasForeignKey(a => a.SelectedPlayerId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(a => new { a.CellId, a.ReceivedAt });
    }
}
