// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Answer of "Right": the stamp to send with the next save, and the holds still to look at.</summary>
/// <param name="Stamp">The new stamp.</param>
/// <param name="Unchecked">
/// The holds not checked yet at that stamp, those the detector was unsure of first. Null when the labels were saved again
/// in the same moment: read the draft.
/// </param>
public sealed record DeviceTrainingRightSaved(int Stamp, IReadOnlyList<Guid>? Unchecked);
