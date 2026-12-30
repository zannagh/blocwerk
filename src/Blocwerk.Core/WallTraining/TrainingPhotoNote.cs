// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>What the owner's list adds to a photo whose approved or downloaded version is not the whole story.</summary>
public enum TrainingPhotoNote
{
    /// <summary>Nothing to add.</summary>
    None,

    /// <summary>It was opened again; what changed since was not sent.</summary>
    ChangesNotSent,

    /// <summary>A newer version waits for an administrator; the approved one stays in downloads.</summary>
    NewerWaits,

    /// <summary>An administrator kept a newer version out; the approved one stays in downloads.</summary>
    NewerNotTaken,

    /// <summary>A download took it, but none of its versions is approved any more.</summary>
    LeftOutNow,

    /// <summary>As <see cref="LeftOutNow"/>, and a newer version waits for an administrator.</summary>
    LeftOutNowNewerWaits,
}
