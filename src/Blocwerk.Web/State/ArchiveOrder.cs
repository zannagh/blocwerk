// <copyright file="ArchiveOrder.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Web.State;

/// <summary>The order of the wall's archive list.</summary>
public static class ArchiveOrder
{
    /// <summary>
    /// The latest archived first, so boulders an update just took off the wall are easy to find and revise back: by the
    /// generation the boulder was last on (a boulder archived by the newest update was on the newest generation), the
    /// chosen sort kept within a generation (a stable sort). The archive has no time of its own to sort by.
    /// </summary>
    /// <typeparam name="T">A list row.</typeparam>
    /// <param name="rows">The rows in the chosen sort.</param>
    /// <param name="generation">A row's boulder generation.</param>
    /// <returns>The rows, latest archived first.</returns>
    public static IEnumerable<T> LatestFirst<T>(IEnumerable<T> rows, Func<T, int> generation) =>
        rows.OrderByDescending(generation);
}
