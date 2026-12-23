// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Core.Public;

/// <summary>
/// A person's own answers, for their own settings and for joining two of their accounts, and nothing else. What others are
/// shown is asked of the database (<see cref="PublicSharingConsent"/>, <see cref="GymSharingConsent"/>): a <see cref="User"/>
/// somebody holds may be old, and it does not know the hidden list.
/// </summary>
public static class OwnSharingAnswer
{
    private static readonly Func<User, bool> UnnamedOnPublicWalls = PublicSharingConsent.MayBeUnnamed.Compile();

    private static readonly Func<User, bool> UnnamedInGyms = GymSharingConsent.MayBeUnnamed.Compile();

    /// <summary>What visitors of public walls see. Who shared before and stopped has the answer "nothing" without having picked it.</summary>
    /// <param name="user">The person.</param>
    /// <returns>Their answer.</returns>
    public static ShownAs OnPublicWalls(User user) => Of(user.SharesInfoOnPublicWalls, user.HiddenOnPublicWalls, UnnamedOnPublicWalls(user));

    /// <summary>What everybody signed in sees in a gym's sections.</summary>
    /// <param name="user">The person.</param>
    /// <returns>Their answer.</returns>
    public static ShownAs InGyms(User user) => Of(user.SharesInfoInGyms, user.HiddenInGyms, UnnamedInGyms(user));

    /// <summary>Whether the made-up name is still an answer on public walls: only until the real one was shown.</summary>
    /// <param name="user">The person.</param>
    /// <returns>True when they may pick it.</returns>
    public static bool AllowsMadeUpOnPublicWalls(User user) => !user.SharedInfoBefore && !user.SharesInfoOnPublicWalls;

    /// <summary>The same in gyms.</summary>
    /// <param name="user">The person.</param>
    /// <returns>True when they may pick it.</returns>
    public static bool AllowsMadeUpInGyms(User user) => !user.SharedInfoInGymsBefore && !user.SharesInfoInGyms;

    // Hidden wins, as in the queries.
    private static ShownAs Of(bool shares, bool hidden, bool mayBeUnnamed) =>
        shares && !hidden ? ShownAs.Name : mayBeUnnamed ? ShownAs.MadeUp : ShownAs.Nothing;
}
