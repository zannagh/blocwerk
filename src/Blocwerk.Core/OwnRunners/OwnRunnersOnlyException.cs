// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.OwnRunners;

/// <summary>The server may not do this: the wall only uses its own runners.</summary>
public sealed class OwnRunnersOnlyException : UserFacingException
{
    public const string Text = "This wall only uses its own runners, so this server does not do that for it.";

    /// <summary>Why a 3D view is not built from photos or a video.</summary>
    public const string NoCapture = "This wall only uses its own runners, so this server does not build a 3D view from its photos or videos. A phone scan still sets up a wall that has no holds yet.";

    /// <summary>Why a wall with holds is not updated from new photos.</summary>
    public const string NoWallUpdate = "This wall only uses its own runners, so it cannot be updated from new photos: no runner can "
        + "find its old holds again. Nothing was changed. Starting the wall over with new photos still works.";

    /// <summary>Why a wall with holds takes no phone scan; the app shows it.</summary>
    public const string NoPhoneScan = "This wall only uses its own runners and already has holds, so it takes no phone scan: "
        + "no runner can find its old holds again. Nothing was uploaded; the scan stays on your phone.";

    /// <summary>Why a scan that is already on the server is not processed for such a wall.</summary>
    public const string NoPhoneScanStart = "This wall only uses its own runners and already has holds, so this scan cannot update "
        + "it: no runner can find its old holds again. Nothing was changed; the scan stays here.";

    public OwnRunnersOnlyException()
        : base(Text)
    {
    }

    public OwnRunnersOnlyException(string message)
        : base(message)
    {
    }
}
