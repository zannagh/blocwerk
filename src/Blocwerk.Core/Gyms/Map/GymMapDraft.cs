// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>What the gym's people edit.</summary>
/// <param name="Document">The draft, or the published map while nothing is changed.</param>
/// <param name="Revision">What a change has to name to be stored.</param>
/// <param name="Differs">Whether publishing would change anything.</param>
/// <param name="ChangedBy">Who last changed the draft, while they still help run the gym.</param>
/// <param name="ChangedAt">When.</param>
/// <param name="PublishedNumber">The version climbers see.</param>
/// <param name="Sections">All open sections of the gym, on the map or not.</param>
public sealed record GymMapDraft(
    GymMapDocument Document,
    int Revision,
    bool Differs,
    string? ChangedBy,
    DateTimeOffset? ChangedAt,
    int? PublishedNumber,
    IReadOnlyList<GymMapOpenSection> Sections);
