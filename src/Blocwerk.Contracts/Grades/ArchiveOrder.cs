// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>The order of the wall's archive list, on the Server's page and in the offline client alike.</summary>
public static class ArchiveOrder
{
    /// <summary>
    /// The latest archived first, so boulders an update just put in the archive are easy to find and revise back: by
    /// when they were archived, newest first; boulders archived before that was recorded come after, the one last on the
    /// newest generation first. The chosen sort is kept among equals (a stable sort).
    /// </summary>
    /// <typeparam name="T">A list row.</typeparam>
    /// <param name="rows">The rows in the chosen sort.</param>
    /// <param name="archivedAt">When a row's boulder was archived, when recorded.</param>
    /// <param name="generation">A row's boulder generation.</param>
    /// <returns>The rows, latest archived first.</returns>
    public static IEnumerable<T> LatestFirst<T>(IEnumerable<T> rows, Func<T, DateTimeOffset?> archivedAt, Func<T, int> generation) =>
        rows.OrderByDescending(r => archivedAt(r).HasValue)
            .ThenByDescending(r => archivedAt(r))
            .ThenByDescending(generation);
}
