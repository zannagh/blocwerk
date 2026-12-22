using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

public class Attempt
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BoulderId { get; set; }

    [ForeignKey(nameof(BoulderId))]
    public Boulder Boulder { get; set; } = null!;

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    public AttemptType Type { get; set; }

    /// <summary>The finished laps of a send or flash on a circuit. Null when not stated, which counts as one lap.</summary>
    public int? Laps { get; set; }

    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// How <see cref="Timestamp"/> is to be read. False: a real instant (a tap, also one delivered later). True: the
    /// wall-clock time the climber picked when logging at a specific date, stored at offset zero, so its date is the day
    /// they meant in no time zone at all. Null records an older attempt whose time convention is unknown.
    /// </summary>
    public bool? TimeIsWallClock { get; set; }

    [MaxLength(512)]
    public string? Notes { get; set; }

    /// <summary>
    /// Client-generated de-duplication key for offline replay. Unique across all attempts
    /// when set, so replaying a queued log after a reconnect cannot create a second row.
    /// </summary>
    public Guid? ClientRequestId { get; set; }

    /// <summary>The training activity this attempt was grouped into (see <see cref="Activity"/>).</summary>
    public Guid? ActivityId { get; set; }

    [ForeignKey(nameof(ActivityId))]
    public Activity? Activity { get; set; }
}
