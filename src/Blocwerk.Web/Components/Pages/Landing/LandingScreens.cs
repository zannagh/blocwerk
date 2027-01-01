// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Landing;

/// <summary>The full screens of the landing page on a phone, in the order one swipes through them.</summary>
internal static class LandingScreens
{
    /// <summary>What each screen is about; a screen's number is its place here, from 1.</summary>
    public static readonly IReadOnlyList<string> Names =
    [
        "Blocwerk",
        "Your wall changes",
        "See which holds get used",
        "Every boulder, outlined",
        "Find your style",
        "The gym, section by section",
        "Watch yourself progress",
        "You choose what others see",
    ];

    /// <summary>The app views, screens 3 to 8. <c>Y</c> and <c>Ly</c> say where the view starts inside the picture (of
    /// 1206 wide), upright and on its side.</summary>
    public static readonly IReadOnlyList<LandingView> Views =
    [
        new(3, "heat", 174, 174, "See which holds get used", "A heat map shows how many boulders use each hold on your wall.", "Heat map of a wall: its holds coloured by how many boulders use them"),
        new(4, "boulder", 174, 330, "Every boulder, outlined", "Start, top, hand and foot holds, drawn on the photo of your wall.", "A boulder in the app: its holds outlined on the photo of the wall"),
        new(5, "styles", 174, 200, "Find your style", "Browse by jug, crimp or sloper, or by power, technical and more.", "The boulder list: all boulders, or by hold type and by style"),
        new(6, "gym", 480, 790, "The gym, section by section", "Tap a section on the map, then filter by colour, grade or style.", "A gym map with its sections and the colours of their boulders"),
        new(7, "activity", 180, 174, "Watch yourself progress", "Sessions, grades over time and a grid of your year.", "The activity page: a grid of the year and the progression by grade"),
        new(8, "visibility", 174, 250, "You choose what others see", "Nothing, a made-up name, or your name. Set once for public walls and once for gyms.", "The choice of what visitors of public walls see of you"),
    ];
}
