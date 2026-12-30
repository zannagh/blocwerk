// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The owner's side of Wall Training. Every call decides the access itself (<see cref="TrainingGate"/>) and answers
/// null, false or an empty list for a project that is not the caller's.
/// </summary>
public interface ITrainingProjectService
{
    Task<IReadOnlyList<TrainingProjectItem>> ListAsync(CancellationToken ct = default);

    Task<TrainingUsage> UsageAsync(CancellationToken ct = default);

    Task<TrainingProjectDetail?> GetAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Whether the project is there and the caller's: the check of <see cref="GetAsync"/> alone, for a page that asks every second.</summary>
    Task<bool> IsMineAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Throws unless the caller may upload a photo of about <paramref name="declaredBytes"/>.</summary>
    Task EnsureCanUploadAsync(long declaredBytes, CancellationToken ct = default);

    /// <summary>Checks and stores a photo as a new project; returns its id.</summary>
    Task<Guid> CreateAsync(byte[] upload, CancellationToken ct = default);

    /// <summary>
    /// Checks and stores a photo read from <paramref name="upload"/> as a new project; returns its id. The stream is
    /// written to disk as it arrives and refused beyond the size limit, and one user has one upload at a time.
    /// </summary>
    Task<Guid> CreateAsync(Stream upload, CancellationToken ct = default);

    Task<bool> RenameAsync(Guid projectId, string title, CancellationToken ct = default);

    Task<bool> SaveRightsAsync(Guid projectId, TrainingRights rights, CancellationToken ct = default);

    /// <summary>Removes the project and its files at once.</summary>
    Task<bool> DeleteAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>The file path of the project's preview picture, or null.</summary>
    Task<string?> PreviewPathAsync(Guid projectId, CancellationToken ct = default);
}
