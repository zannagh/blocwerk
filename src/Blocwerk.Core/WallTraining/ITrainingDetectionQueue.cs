// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>Where a training photo goes to have its holds detected.</summary>
public interface ITrainingDetectionQueue
{
    void Enqueue(Guid projectId);
}
