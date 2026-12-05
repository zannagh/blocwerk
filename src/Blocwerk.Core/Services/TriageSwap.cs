// <copyright file="TriageSwap.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Services;

/// <summary>A detection kept although it lies inside a carried hold, because its colour says another hold is there now.</summary>
/// <param name="DetectionId">The staged detection.</param>
/// <param name="OldHoldId">The old hold no detection carries that it lies in, or null when it lies in a found-again hold.</param>
public readonly record struct TriageSwap(Guid DetectionId, Guid? OldHoldId);
