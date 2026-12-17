// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>What a tap does in the Pull tool.</summary>
public enum PullTap
{
    /// <summary>Nothing: a tap off every hold with none chosen.</summary>
    None,

    /// <summary>The tapped hold becomes the chosen one.</summary>
    Choose,

    /// <summary>The chosen hold is aimed at the tap.</summary>
    Aim,
}
