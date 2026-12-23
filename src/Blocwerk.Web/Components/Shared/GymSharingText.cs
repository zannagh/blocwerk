// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// What the privacy page says about the made-up name in a gym's sections. The words follow <see cref="SectionNames.ShowsClipsOfWhoDoesNotShare"/>, so they cannot promise
/// another rule than the one that holds.
/// </summary>
public static class GymSharingText
{
    /// <summary>Gets what the privacy page says after "with the answer "My activity under a made-up name" (the default), ".</summary>
    public static string NeverShared => SectionNames.ShowsClipsOfWhoDoesNotShare
        ? "others read your comments and can watch the beta videos you uploaded there, under a made-up name. It is another one on every "
            + "boulder and on every visit. Unlike on a public wall, your videos are shown, and a video can show who you are;"
        : "others read your comments there under a made-up name. It is another one on every boulder and on every visit. The beta videos "
            + "you uploaded there are shown to you alone;";
}
