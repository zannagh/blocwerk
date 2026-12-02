using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A live climbing session: the user has told the app they are on a wall right now. It is
/// deliberately lightweight — a start time and the wall — and auto-closes once its day passes,
/// so a forgotten session never runs forever.
/// </summary>
public class ClimbingSession
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    public Guid WallId { get; set; }

    [ForeignKey(nameof(WallId))]
    public Wall Wall { get; set; } = null!;

    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>When the session was closed, or null while it is still live.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>
    /// Closed by the app rather than ended by the climber (see <see cref="Services.SessionService"/>): the end
    /// is the last sign of climbing, and the session is no measure of any activity's length.
    /// </summary>
    public bool AutoClosed { get; set; }

    /// <summary>The history entry this session belongs to; null while live, when too short and when auto-closed.</summary>
    public Guid? ActivityId { get; set; }

    [ForeignKey(nameof(ActivityId))]
    public Activity? Activity { get; set; }

    /// <summary>
    /// The replay key a client sent with the write (a phone's offline queue), unique per user: the same key again returns
    /// this row instead of saving a second one. Null for writes that came without one.
    /// </summary>
    public Guid? ClientRequestId { get; set; }
}
