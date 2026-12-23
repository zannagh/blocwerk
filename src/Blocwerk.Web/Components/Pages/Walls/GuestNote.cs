// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>The lines that tell a guest of a public wall what they are looking at.</summary>
public static class GuestNote
{
    /// <summary>Beside names that may be made up.</summary>
    public const string MadeUpNames = "People who don't share their info appear under a made-up name, a new one on every visit, or not at all if they chose that.";

    /// <summary>Under the clips, whether there are more or not.</summary>
    public const string Videos = "Members of this wall can see every beta video.";

    /// <summary>Under the member list, whether there are more or not.</summary>
    public const string Members = "Members who don't share their info aren't listed.";

    /// <summary>Under the leaderboard, where the owner shows it.</summary>
    public const string Scores = "Climbs count from the next day on. People who don't share their info appear under a made-up name, or not at all if they chose that.";

    /// <summary>In place of the leaderboard.</summary>
    public const string Leaderboard = "Only members of this wall can see the leaderboard.";
}
