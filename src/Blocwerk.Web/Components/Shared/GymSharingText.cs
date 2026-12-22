// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// What the account page says, and the privacy page will say once sections can be added, about somebody who never shared their
/// info, in a gym's sections. The words follow <see cref="SectionNames.ShowsClipsOfWhoDoesNotShare"/>, so they cannot promise
/// another rule than the one that holds.
/// </summary>
public static class GymSharingText
{
    /// <summary>Gets the account page's sentence for the setting being off.</summary>
    public static string Off => SectionNames.ShowsClipsOfWhoDoesNotShare
        ? "Off: they read your comments and can watch the videos you uploaded there, under a made-up name. A video can still show who you are."
        : "Off: they read your comments there under a made-up name, and your videos are not shown.";

    /// <summary>Gets what the privacy page says after "If you never shared your info in gyms (the default), ".</summary>
    public static string NeverShared => SectionNames.ShowsClipsOfWhoDoesNotShare
        ? "others read your comments and can watch the beta videos you uploaded there, under a made-up name. It is another one on every "
            + "boulder and on every visit. Unlike on a public wall, your videos are shown, and a video can show who you are;"
        : "others read your comments there under a made-up name. It is another one on every boulder and on every visit. The beta videos "
            + "you uploaded there are shown to you alone;";
}
