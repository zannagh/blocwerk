// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>Puts a clip into the states a server's clips are in.</summary>
internal static class ClipStates
{
    /// <summary>Converted by today's converter.</summary>
    public const string Converted = "converted";

    /// <summary>Not converted, but cleaned.</summary>
    public const string FailedButClean = "failed, but clean";

    /// <summary>From before the cleaning, and not tried yet: what the migration makes of every clip there is.</summary>
    public const string OldReady = "old, ready";

    /// <summary>As <see cref="OldReady"/>, of a clip whose conversion had failed.</summary>
    public const string OldFailed = "old, failed";

    /// <summary>Neither converted nor cleaned.</summary>
    public const string RefusedFailed = "cannot be cleaned, failed";

    /// <summary>An old clip that was tried and cannot be cleaned.</summary>
    public const string RefusedReady = "cannot be cleaned, ready";

    public static async Task PutAsync(WallTestHarness h, Guid videoId, string state)
    {
        var status = state is Converted or OldReady or RefusedReady ? BetaVideoEncodingStatus.Ready : BetaVideoEncodingStatus.Failed;
        DateTimeOffset? cleanedAt = state is Converted or FailedButClean ? DateTimeOffset.UtcNow : null;
        var membersKeep = state is OldReady or OldFailed;
        await using var db = h.CreateContext();
        await db.BetaVideos.Where(v => v.Id == videoId).ExecuteUpdateAsync(s => s
            .SetProperty(v => v.EncodingStatus, status)
            .SetProperty(v => v.MetadataRemovedAt, cleanedAt)
            .SetProperty(v => v.MembersKeepUncleaned, membersKeep));
    }
}
