// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Components.Pages.WallTraining;

/// <summary>The answers on the Finish sheet so far. The page keeps them, so closing the sheet to mark people loses nothing.</summary>
public sealed class TrainingFinishDraft
{
    /// <summary>Every hold has an outline; null until answered.</summary>
    public bool? EveryHold { get; set; }

    /// <summary>A person is in the photo; null until answered.</summary>
    public bool? Person { get; set; }

    /// <summary>The owner took it; null until answered.</summary>
    public bool? OwnPhoto { get; set; }

    /// <summary>The source as answered here; null while it is still the saved one.</summary>
    public TrainingRights? Rights { get; set; }
}
