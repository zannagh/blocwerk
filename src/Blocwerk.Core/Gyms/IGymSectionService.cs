// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>
/// The sections of a gym, for the gym's admins and moderators alone; anybody else, a suspended account and a kiosk tablet
/// are refused with <see cref="UnauthorizedAccessException"/> or as on every kiosk. A section is never deleted: archived,
/// it keeps what climbers wrote there.
/// </summary>
public interface IGymSectionService
{
    /// <summary>The gym's sections by name, the archived ones last.</summary>
    Task<IReadOnlyList<GymSectionView>> ListAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Adds a section; its owner is the gym's owner, whoever adds it.</summary>
    Task<GymSectionView> AddAsync(Guid gymId, string name, CancellationToken ct = default);

    /// <summary>Renames a section.</summary>
    Task RenameAsync(Guid sectionId, string name, CancellationToken ct = default);

    /// <summary>Archives a section, or opens it again.</summary>
    Task SetArchivedAsync(Guid sectionId, bool archived, CancellationToken ct = default);
}
