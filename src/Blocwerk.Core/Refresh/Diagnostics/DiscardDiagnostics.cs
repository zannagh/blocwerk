// <copyright file="DiscardDiagnostics.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>One detection the triage left out, in <see cref="UpdateDiagnostics"/>.</summary>
/// <param name="DetectionId">The detection (staged hold).</param>
/// <param name="Reason">The reason (<see cref="Enums.NewHoldDiscardReason"/>).</param>
public sealed record DiscardDiagnostics(Guid DetectionId, string Reason);
