// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>
/// A gym's map. Climbers read the published version; the gym's admins and moderators edit one shared draft and publish it.
/// Every call is refused on a kiosk tablet; all but <see cref="PublishedAsync"/> are for the gym's people alone.
/// </summary>
public interface IGymMapService
{
    /// <summary>The published map with the sections' names of now; null when there is none or the reader may not read the gym's sections.</summary>
    Task<GymMapDocument?> PublishedAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>The draft.</summary>
    Task<GymMapDraft> DraftAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Stores the draft, when <paramref name="revision"/> is still the current one.</summary>
    Task<GymMapSaved> SaveDraftAsync(Guid gymId, GymMapDocument document, int revision, CancellationToken ct = default);

    /// <summary>Goes back to the published map.</summary>
    Task<GymMapSaved> DiscardDraftAsync(Guid gymId, int revision, CancellationToken ct = default);

    /// <summary>What publishing the draft as it is stored now would change; empty when nothing differs.</summary>
    Task<IReadOnlyList<GymMapChange>> ChangesAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Publishes the draft as the next version, creating and renaming sections as it says.</summary>
    Task<GymMapPublished> PublishAsync(Guid gymId, int revision, CancellationToken ct = default);

    /// <summary>The versions kept, newest first.</summary>
    Task<IReadOnlyList<GymMapVersion>> VersionsAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>One version's map, or null when it is not kept.</summary>
    Task<GymMapOldVersion?> VersionAsync(Guid gymId, int number, CancellationToken ct = default);

    /// <summary>Makes a version the draft. Climbers see no change.</summary>
    Task<GymMapSaved> RestoreAsync(Guid gymId, int number, int revision, CancellationToken ct = default);
}
