// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Attention;

/// <summary>What an entry of "Needs your attention" is, in the order the page shows them.</summary>
public enum AttentionKind
{
    Report,
    AccessRequest,
    GymSuggestion,
    WallRequest,
    GymClaim,
    WallUpdate,
    DisputedGrade,
    HoldProduct,
    TrainingPhotos,
    NewGym,
}
