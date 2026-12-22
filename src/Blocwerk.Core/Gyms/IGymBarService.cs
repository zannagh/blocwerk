// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Barring people from taking part in a gym's sections, for the gym's admins alone, and never from a kiosk tablet. The admins read
/// made-up names there, so a bar starts from what somebody left and has a number: no call takes an account or answers with one.
/// </summary>
public interface IGymBarService
{
    /// <summary>Who is barred, the latest first.</summary>
    Task<IReadOnlyList<GymBarView>> ListAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>
    /// Bars whoever wrote the comment, uploaded the clip or added the boulder, unless they help run the gym. Barring twice changes
    /// nothing, and the answer does not tell: two comments would otherwise be known as one person's.
    /// </summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="kind">A comment, a clip or a boulder.</param>
    /// <param name="targetId">Which one, in one of the gym's sections.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when they are barred.</returns>
    Task BarAsync(Guid gymId, ReportTargetKind kind, Guid targetId, CancellationToken ct = default);

    /// <summary>
    /// Bars whoever a report in the gym's queue is about, as <see cref="BarAsync"/> does. The report keeps whose it was, so this
    /// also works once the comment or clip is deleted.
    /// </summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="reportId">The report, open or closed.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when they are barred.</returns>
    Task BarByReportAsync(Guid gymId, Guid reportId, CancellationToken ct = default);

    /// <summary>
    /// Takes down everything somebody barred added to the gym's sections: comments, ratings, grade votes and beta videos are deleted, the
    /// boulders they added are archived, as others logged there. Their own logs stay theirs. Can be repeated.
    /// </summary>
    /// <returns>How many of them went, all kinds together.</returns>
    Task<int> TakeDownAsync(Guid gymId, Guid barId, CancellationToken ct = default);

    /// <summary>Lifts a bar; nothing happens when there is none.</summary>
    Task LiftAsync(Guid gymId, Guid barId, CancellationToken ct = default);
}
