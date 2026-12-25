// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>One version of a gym's map, for its people.</summary>
/// <param name="Document">What going back to it brings: without the sections that were closed since.</param>
/// <param name="Shown">What it showed when it was published, those sections too.</param>
/// <param name="Gone">The names of those sections, which do not come back.</param>
public sealed record GymMapOldVersion(GymMapDocument Document, GymMapDocument Shown, IReadOnlyList<string> Gone);
