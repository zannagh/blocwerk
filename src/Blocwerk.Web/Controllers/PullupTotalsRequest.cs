// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>PUT /api/v1/me/training/pullups/by-key/{key}</c>: the session with all sets so far.</summary>
public sealed class PullupTotalsRequest : TrainingTotalsRequest
{
    /// <summary>The repetitions of all sets together, not per set.</summary>
    public int Repetitions { get; set; }
}
