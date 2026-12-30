// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Walls;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>What a wall's owner agrees to with the wall's switch.</summary>
/// <param name="Version">The version of the text; send it back with the agreement.</param>
/// <param name="Paragraphs">The text, in this order.</param>
public sealed record DeviceTrainingWallText(int Version, IReadOnlyList<string> Paragraphs)
{
    /// <summary>The text as it is now.</summary>
    internal static DeviceTrainingWallText Current { get; } = new(TrainingWallStatement.Version, TrainingWallStatement.Text.Split("\n\n"));
}
