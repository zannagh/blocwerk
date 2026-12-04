// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Configuration;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Keeps uploads from using up the server's memory: one upload in progress per user, and only
/// <see cref="TrainingSettings.ParallelIntakes"/> photos decoded at once across all users. An upload is written to disk
/// as it arrives, so a waiting one holds no memory.
/// </summary>
public sealed class TrainingUploadSlots(BlocwerkSettings settings)
{
    public const string Busy = "Your previous photo is still being uploaded. Try again when it is done.";

    private readonly ConcurrentDictionary<Guid, byte> uploading = new();
    private readonly SemaphoreSlim intake = new(Math.Max(1, settings.Training.ParallelIntakes));

    public long MaxUploadBytes => settings.Training.MaxUploadBytes;

    /// <summary>The user's one upload; refused while another of theirs runs.</summary>
    public TrainingSlot EnterUser(Guid userId) =>
        uploading.TryAdd(userId, 0)
            ? new TrainingSlot(() => uploading.TryRemove(userId, out _))
            : throw new TrainingRefusedException(Busy);

    /// <summary>A turn to decode a photo.</summary>
    public async Task<TrainingSlot> EnterIntakeAsync(CancellationToken ct)
    {
        await intake.WaitAsync(ct);
        return new TrainingSlot(() => intake.Release());
    }
}
