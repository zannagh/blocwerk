// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Roadmap;

/// <summary>The public roadmap, read from the repository's issues and milestones and cached.</summary>
public interface IRoadmapService
{
    /// <summary>Gets the repository read, as owner/name, for links to its issues.</summary>
    string Repository { get; }

    /// <summary>
    /// The last good answer, or null when GitHub never gave one. Never throws and never waits longer than the
    /// configured timeout.
    /// </summary>
    /// <param name="cancellationToken">The caller's.</param>
    /// <returns>Issues and milestones.</returns>
    Task<RoadmapData?> GetAsync(CancellationToken cancellationToken = default);
}
