// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>The disputed grades of a wall or a gym's section, for who may see its votes.</summary>
public interface IGradeDisputeReader
{
    /// <summary>The disputes of a wall's boulders.</summary>
    /// <param name="wallId">The wall or section.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Empty for a read-only guest, anybody who is not on the wall, and a tablet nobody has picked.</returns>
    Task<IReadOnlyList<GradeDispute>> ForWallAsync(Guid wallId, CancellationToken ct = default);
}
