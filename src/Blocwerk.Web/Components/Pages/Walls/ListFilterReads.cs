// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The stored list filters of the wall a page is opening, from the start of their read until they are on. The page stays
/// alive from wall to wall, so the loads of the wall before may still end in between: they neither get nor drop the
/// next wall's read.
/// </summary>
internal sealed class ListFilterReads
{
    private ListFilterRead? current;

    /// <summary>A wall is being opened; its read takes the place of any other.</summary>
    /// <param name="read">Its read, or null where nothing is stored.</param>
    public void Begin(ListFilterRead? read) => current = read;

    /// <summary>The wall's loads have ended.</summary>
    /// <param name="read">What <see cref="Begin"/> was given for it.</param>
    public void End(ListFilterRead? read)
    {
        if (ReferenceEquals(current, read))
        {
            current = null;
        }
    }

    /// <summary>Waits for the read of a wall. Every load of that wall waits for it, and the first one to go on gets the answer.</summary>
    /// <param name="wallId">The wall that is being loaded.</param>
    /// <returns>The read, finished, when its filters are to be put on now; else null.</returns>
    public async Task<ListFilterRead?> TakeAsync(Guid wallId)
    {
        if (current is not { } read || read.WallId != wallId)
        {
            return null;
        }

        await read.Cookie;
        if (!ReferenceEquals(current, read))
        {
            return null;
        }

        current = null;
        return read;
    }
}
