// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>A training merge or split that was saved: the wall tools' answer, and the draft's new stamp.</summary>
/// <param name="BatchId">Undoes it.</param>
/// <param name="KeptHoldId">The hold that stayed.</param>
/// <param name="OtherHoldId">The merged-away hold, or the new part.</param>
/// <param name="MovedBoulders">Always 0: a training photo has no boulders.</param>
/// <param name="FlaggedForReview">Always 0, likewise.</param>
/// <param name="Stamp">The draft's stamp now.</param>
public sealed record DeviceTrainingToolResult(
    Guid BatchId, Guid KeptHoldId, Guid OtherHoldId, int MovedBoulders, int FlaggedForReview, int Stamp);
