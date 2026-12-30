// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Walls;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>One list of what is used, or not used, of a wall.</summary>
/// <param name="Heading">What the list says.</param>
/// <param name="Items">Its lines, in this order.</param>
public sealed record DeviceTrainingWallFactList(string Heading, IReadOnlyList<string> Items)
{
    internal static DeviceTrainingWallFactList From(TrainingWallFactList list) => new(list.Heading, list.Items);
}
