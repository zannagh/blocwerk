// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>Whether a change to a panel's photo also takes a training photo back, to say so before it is made.</summary>
public interface ITrainingPanelNotice
{
    /// <summary>True only for an admin of the wall, and only where this panel has a training photo.</summary>
    Task<bool> HasTrainingPhotoAsync(Guid wallId, Guid panelId, CancellationToken ct = default);
}
