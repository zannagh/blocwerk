// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Components.Shared.ProfilePanes;

/// <summary>
/// The words of one of the two "what others see of you" cards (<see cref="ProfileShownAsCard"/>). The privacy page describes the
/// same answers under the same names.
/// </summary>
/// <param name="Title">The card's heading.</param>
/// <param name="Question">What is asked.</param>
/// <param name="Nothing">What others see with that answer.</param>
/// <param name="MadeUp">The same for the made-up name.</param>
/// <param name="Name">The same for the own name.</param>
/// <param name="MadeUpRefused">Why the made-up name is no answer any more.</param>
/// <param name="ToNothing">What saving it changes.</param>
/// <param name="ToMadeUp">The same for the way back to a made-up name.</param>
/// <param name="ToName">The same for the own name.</param>
/// <param name="StaysTheSame">What no answer changes.</param>
public sealed record ShownAsText(
    string Title,
    string Question,
    string Nothing,
    string MadeUp,
    string Name,
    string MadeUpRefused,
    string ToNothing,
    string ToMadeUp,
    string ToName,
    IReadOnlyList<string> StaysTheSame)
{
    /// <summary>Gets the words for the visitors of public walls.</summary>
    public static ShownAsText PublicWalls { get; } = new(
        "Public walls",
        "What do visitors see of you who are not members of the wall? Members of your walls see you as before.",
        "No comments, no climbs, no scores, no videos. Boulders you set stay on the wall, by “a setter”.",
        "The boulders you set, your climbs, your scores where the wall shows its leaderboard, and comments you write after you have "
            + "closed our notice. The name changes with every visit. No picture and no videos.",
        "All of that with your name, your picture and your videos, and all your comments, also old ones.",
        "Not possible any more: visitors have seen your name on your comments and climbs.",
        "Visitors stop seeing you, at the latest when they load the page again. What somebody has already read or copied can’t be taken back.",
        "Visitors see your boulders, climbs and scores again, also from the time in between. Of your comments they read only those you "
            + "write from now on.",
        "Visitors then know which comments and climbs are yours. You can’t go back to a made-up name after that, only to “Nothing”.",
        [
            "Unless your answer is “My name”, we take your name out of other people’s comments for visitors, where we recognise it.",
            "A boulder’s name and its rules stay as they were written, also with your name in them.",
            "Photos of the wall stay public, also with you in them. They are not part of this setting.",
        ]);

    /// <summary>
    /// Gets the words for a gym's sections. They hold as long as clips of who does not share are not shown there
    /// (<see cref="Blocwerk.Core.Gyms.SectionNames.ShowsClipsOfWhoDoesNotShare"/>).
    /// </summary>
    public static ShownAsText Gyms { get; } = new(
        "Gyms",
        "What does everybody who is signed in see of you in the sections of a gym? Your answer for public walls does not count here.",
        "No comments and no videos. Boulders you add stay and don’t say whose they are.",
        "Your comments, under a name that is another one on every boulder and every visit. Your videos are shown to you alone.",
        "Your comments and videos with your name, also old ones, and your name on boulders you add. No picture.",
        "Not possible any more: others have seen your name with your comments.",
        "Others stop seeing your comments and videos there, at the latest when they load the page again. What somebody has already read "
            + "or copied can’t be taken back.",
        "Others read your comments there again, also those you wrote in between.",
        "Others then know which comments are yours and can watch your videos. You can’t go back to a made-up name after that, only to “Nothing”.",
        [
            "The gym’s admins and moderators see the same as everybody else.",
            "Your vote on a grade counts as a number, without a name.",
            "You still see your own comments and videos there.",
        ]);

    /// <summary>The answer's name on the card.</summary>
    public static string Label(ShownAs answer) => answer switch
    {
        ShownAs.Nothing => "Nothing",
        ShownAs.MadeUp => "My activity under a made-up name",
        _ => "My name",
    };

    /// <summary>What others see with the answer.</summary>
    public string Meaning(ShownAs answer) => answer switch
    {
        ShownAs.Nothing => Nothing,
        ShownAs.MadeUp => MadeUp,
        _ => Name,
    };

    /// <summary>What saving the answer changes.</summary>
    public string Consequence(ShownAs answer) => answer switch
    {
        ShownAs.Nothing => ToNothing,
        ShownAs.MadeUp => ToMadeUp,
        _ => ToName,
    };
}
