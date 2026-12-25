// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>What the builder's script is given of a gym: the draft, and what publishing it would change.</summary>
public sealed record GymMapLoaded(
    GymMapDocument Document,
    int Revision,
    int? PublishedNumber,
    IReadOnlyList<GymMapOpenSection> Sections,
    IReadOnlyList<GymMapChange> Changes,
    string Pictures);
