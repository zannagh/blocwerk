// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Body of a training split and its preview: the wall tools' stroke, and the draft's stamp for the split.</summary>
/// <param name="Stroke">The cut, as points on the photo (0..1).</param>
/// <param name="Stamp">The draft's stamp when the app read it; not needed for a preview.</param>
public sealed record DeviceTrainingSplitRequest(IReadOnlyList<NormalizedPoint>? Stroke, int? Stamp);
