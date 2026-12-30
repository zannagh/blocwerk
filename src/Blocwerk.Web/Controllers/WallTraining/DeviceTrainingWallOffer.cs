// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Walls;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>What the owner can make training photos from now.</summary>
/// <param name="Generation">
/// The wall's version the offer is about, to send with "make". Null when nothing is offered: switched off, the text or the
/// notice to be read first, a look-over still waiting, or no panel photos.
/// </param>
/// <param name="Panels">The wall's panel photos, top to bottom, then left to right; those with a project have one already.</param>
public sealed record DeviceTrainingWallOffer(int? Generation, IReadOnlyList<DeviceTrainingWallPanel> Panels)
{
    internal static DeviceTrainingWallOffer From(TrainingWallOffer? offer) =>
        offer is null ? new(null, []) : new(offer.Generation, [.. offer.Panels.Select(DeviceTrainingWallPanel.From)]);
}
