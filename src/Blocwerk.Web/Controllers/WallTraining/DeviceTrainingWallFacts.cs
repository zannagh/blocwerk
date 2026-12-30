// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Walls;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>What the owner is shown beside the wall's switch, on or off, in the website's words.</summary>
/// <param name="Used">What of the wall is used for training.</param>
/// <param name="NotUsed">What is not.</param>
/// <param name="Note">What stays visible, who looks at the photos and what is published.</param>
public sealed record DeviceTrainingWallFacts(DeviceTrainingWallFactList Used, DeviceTrainingWallFactList NotUsed, string Note)
{
    /// <summary>The text as it is now.</summary>
    internal static DeviceTrainingWallFacts Current { get; } = new(
        DeviceTrainingWallFactList.From(TrainingWallFacts.Used),
        DeviceTrainingWallFactList.From(TrainingWallFacts.NotUsed),
        TrainingWallFacts.Note);
}
