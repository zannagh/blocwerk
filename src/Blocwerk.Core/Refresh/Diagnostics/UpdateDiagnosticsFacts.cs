// <copyright file="UpdateDiagnosticsFacts.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>What <see cref="UpdateDiagnosticsCollector"/> reads of one matching.</summary>
/// <param name="WallId">The wall.</param>
/// <param name="StagedGeneration">The generation being prepared.</param>
/// <param name="AutoMatchStatus">The centre panel's matching status.</param>
/// <param name="UnalignedPanelIds">Staged panels whose photo could not be lined up.</param>
/// <param name="OldHolds">The old holds that were matched.</param>
/// <param name="Carryover">The pairs at the end of the matching.</param>
/// <param name="RemovedCandidates">The old holds without a twin.</param>
/// <param name="Looks">The look check's outcome.</param>
/// <param name="Discards">The triage's discards.</param>
internal sealed record UpdateDiagnosticsFacts(
    Guid WallId,
    int StagedGeneration,
    AutoMatchStatus AutoMatchStatus,
    IReadOnlyCollection<Guid> UnalignedPanelIds,
    IReadOnlyList<Hold> OldHolds,
    IReadOnlyList<CarryoverProposal> Carryover,
    IReadOnlyCollection<Guid> RemovedCandidates,
    LookOutcome Looks,
    IReadOnlyDictionary<Guid, NewHoldDiscardReason> Discards);
