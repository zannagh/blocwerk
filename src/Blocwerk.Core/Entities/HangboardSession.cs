using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

public class HangboardSession : ITrainingSession
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    public int EdgeSizeMm { get; set; }

    public double AdditionalWeightKg { get; set; }

    /// <summary>The time hung in all sets together, not per set.</summary>
    public TimeSpan Duration { get; set; }

    public int Sets { get; set; } = 1;

    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;

    [MaxLength(512)]
    public string? Notes { get; set; }

    /// <summary>The training activity this session was grouped into (see <see cref="Activity"/>).</summary>
    public Guid? ActivityId { get; set; }

    /// <summary>
    /// The replay key a client sent with the write (a phone's offline queue), unique per user: the same key again returns
    /// this row instead of saving a second one. Null for writes that came without one.
    /// </summary>
    public Guid? ClientRequestId { get; set; }

    /// <summary>The number the client gave the state saved last; 0 when it numbers none. A lower one is an earlier state.</summary>
    public int Revision { get; set; }

    [ForeignKey(nameof(ActivityId))]
    public Activity? Activity { get; set; }
}
