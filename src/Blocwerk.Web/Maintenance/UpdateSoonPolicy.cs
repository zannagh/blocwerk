// <copyright file="UpdateSoonPolicy.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Web.State;

namespace Blocwerk.Web.Maintenance;

/// <summary>
/// Whether a waiting deploy may raise the "updating soon" notice: only when open editors are what holds the gate. While
/// background work holds it (it can take hours) people are not asked to save; the notice comes once that work is done
/// or reports an end within <see cref="BackgroundAlmostDone"/>.
/// </summary>
public static class UpdateSoonPolicy
{
    /// <summary>How close to its end background work must be for the notice to go out alongside it.</summary>
    public static readonly TimeSpan BackgroundAlmostDone = TimeSpan.FromMinutes(5);

    /// <summary>Null when the notice may be raised, else why not (for the log).</summary>
    /// <param name="entries">The registry's live entries.</param>
    /// <param name="now">One clock for the whole decision.</param>
    /// <param name="presence">The gate's presence rules.</param>
    /// <param name="backgroundEtaSeconds">Seconds until background work expects to be done, 0 when it reports none.</param>
    public static string? WhyNot(
        IReadOnlyCollection<EditActivityEntry> entries, DateTimeOffset now, EditPresenceOptions presence, int backgroundEtaSeconds)
    {
        var holding = entries.Where(e => EditDeployGatePolicy.HoldsGate(e, now, presence)).ToList();
        if (!holding.Any(e => !EditActivityPolicy.IsBackgroundWork(e.EditKind)))
        {
            return "no open editor holds the deploy";
        }

        var background = holding.Any(e => EditActivityPolicy.IsBackgroundWork(e.EditKind));
        var almostDone = backgroundEtaSeconds > 0 && backgroundEtaSeconds <= BackgroundAlmostDone.TotalSeconds;
        return background && !almostDone ? "background work holds the deploy and is not about to finish" : null;
    }
}
