// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

public enum TrainingProjectState
{
    /// <summary>Being labelled; nothing of it can be exported.</summary>
    Draft = 0,

    /// <summary>At least one frozen bundle version exists.</summary>
    Confirmed = 1,

    /// <summary>Taken back by its owner. Final.</summary>
    Withdrawn = 2,
}
