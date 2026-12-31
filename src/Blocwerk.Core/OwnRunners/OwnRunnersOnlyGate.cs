// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Logging;
using Blocwerk.Core.Data;
using Blocwerk.Core.Recognition.Remote;

namespace Blocwerk.Core.OwnRunners;

/// <summary>What the server asks before it looks at a wall's photos itself.</summary>
public sealed class OwnRunnersOnlyGate(RootDbContextFactory dbContextFactory, ILogger<OwnRunnersOnlyGate>? logger = null)
{
    /// <summary>Gets or sets a value indicating whether a call with no wall in scope is refused (the tests) instead of logged.</summary>
    internal static bool RefuseUnscoped { get; set; }

    public bool Applies(Guid wallId)
    {
        using var db = dbContextFactory.CreateDbContext();
        return OwnRunnersOnlyWalls.In(db).Any(id => id == wallId);
    }

    /// <exception cref="OwnRunnersOnlyException">The wall only uses its own runners.</exception>
    public void EnsureServerMay(Guid wallId)
    {
        if (Applies(wallId))
        {
            throw new OwnRunnersOnlyException();
        }
    }

    /// <summary>Like <see cref="EnsureServerMay"/> for the wall of the open <see cref="RecognitionWallScope"/>, if any.</summary>
    public void EnsureServerMayInScope()
    {
        if ((RecognitionWallScope.Current ?? ServerReadScope.Current) is { } wallId)
        {
            EnsureServerMay(wallId);
            return;
        }

        if (RefuseUnscoped)
        {
            throw new InvalidOperationException("A photo would be read without a wall in scope: open a RecognitionWallScope.");
        }

        logger?.LogError("A photo is read without a wall in scope, so 'only my own runners' was not asked. {Stack}", Environment.StackTrace);
    }
}
