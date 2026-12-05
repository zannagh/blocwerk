// <copyright file="UpdateDiagnostics.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>
/// What one matching of a panel update weighed (<see cref="UpdateDiagnosticsSettings"/>): the thresholds in force, every
/// old hold with the detections it was paired with and their scores, and every detection the triage left out with why.
/// The matcher itself only hands back the pairs it proposes; candidates it rejected inside are not known here.
/// </summary>
/// <param name="WallId">The wall.</param>
/// <param name="StagedGeneration">The generation being prepared.</param>
/// <param name="AutoMatchStatus">The centre panel's matching status.</param>
/// <param name="UnalignedPanelIds">Staged panels whose photo could not be lined up with the old one.</param>
/// <param name="Thresholds">The thresholds by name.</param>
/// <param name="OldHolds">Every old hold that was matched.</param>
/// <param name="Discards">Every detection the triage left out.</param>
public sealed record UpdateDiagnostics(
    Guid WallId,
    int StagedGeneration,
    string AutoMatchStatus,
    IReadOnlyList<Guid> UnalignedPanelIds,
    IReadOnlyDictionary<string, double> Thresholds,
    IReadOnlyList<OldHoldDiagnostics> OldHolds,
    IReadOnlyList<DiscardDiagnostics> Discards)
{
    /// <summary>Gets the run, set when it is written.</summary>
    public Guid? RefreshId { get; init; }

    /// <summary>Gets when it was written.</summary>
    public DateTimeOffset? WrittenAt { get; init; }

    /// <summary>The same diagnostics with the scan check's objections on the old holds they concern.</summary>
    /// <param name="objections">The objections by old hold id.</param>
    /// <returns>The diagnostics.</returns>
    public UpdateDiagnostics WithScanObjections(IReadOnlyDictionary<Guid, ScanObjectionDiagnostics> objections) =>
        objections.Count == 0
            ? this
            : this with { OldHolds = OldHolds.Select(h => objections.TryGetValue(h.OldHoldId, out var o) ? h with { ScanObjection = o } : h).ToList() };
}
