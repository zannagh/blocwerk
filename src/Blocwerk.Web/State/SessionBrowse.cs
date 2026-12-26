// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.State;

/// <summary>
/// Where Browse leads while a session runs on a wall or in a gym: to the boulder last looked at there, or to that wall's
/// boulders or that gym's page. The last boulders are kept here only, for as long as the page is open (one instance per circuit).
/// </summary>
public sealed class SessionBrowse
{
    /// <summary>Where Browse leads without a session, and in one that has no place.</summary>
    public const string Everywhere = "/walls";

    private const string Walls = "walls";
    private const string Gyms = "gyms";

    private readonly Dictionary<(string Kind, Guid Place), Guid> last = [];

    /// <summary>Whether the page belongs to the Browse tab, so that a tap on Browse is a second one.</summary>
    /// <param name="path">The page's path.</param>
    /// <returns>True for walls and gyms and everything below them.</returns>
    public static bool IsBrowsing(string path) => Segments(path) is [Walls or Gyms, ..];

    /// <summary>The wall's boulders or the gym's page of the session's place; the list of walls without a place.</summary>
    /// <param name="session">The live session, or null.</param>
    /// <returns>The address.</returns>
    public static string BrowserOf(ClimbingSession? session) => session switch
    {
        { WallId: { } wall } => $"/{Walls}/{wall}?view=boulders",
        { GymId: { } gym } => $"/{Gyms}/{gym}",
        _ => Everywhere,
    };

    /// <summary>The address of a boulder in the session's place.</summary>
    /// <param name="session">The live session, on a wall or in a gym.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <returns>The address.</returns>
    public static string BoulderHref(ClimbingSession session, Guid boulderId) =>
        session.WallId is { } wall ? $"/{Walls}/{wall}/boulders/{boulderId}" : $"/{Gyms}/{session.GymId}/boulders/{boulderId}";

    /// <summary>Remembers the boulder when the page is a boulder's own; its forms and shared links do not count.</summary>
    /// <param name="path">The page's path.</param>
    public void Look(string path)
    {
        if (Segments(path) is [(Walls or Gyms) and var kind, var place, "boulders", var boulder]
            && Guid.TryParse(place, out var placeId) && Guid.TryParse(boulder, out var boulderId))
        {
            last[(kind, placeId)] = boulderId;
        }
    }

    /// <summary>The boulder last looked at in the session's place, or null.</summary>
    /// <param name="session">The live session, or null.</param>
    /// <returns>The boulder.</returns>
    public Guid? LastIn(ClimbingSession? session) => session switch
    {
        { WallId: { } wall } => Find(Walls, wall),
        { GymId: { } gym } => Find(Gyms, gym),
        _ => null,
    };

    private static string[] Segments(string path) => path.ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);

    private Guid? Find(string kind, Guid place) => last.TryGetValue((kind, place), out var boulder) ? boulder : null;
}
