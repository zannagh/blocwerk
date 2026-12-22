// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What the player says under a clip that is not as its uploader would expect.</summary>
internal static class BetaClipNote
{
    /// <summary>The note, or null when there is nothing to say.</summary>
    /// <param name="clip">The clip that is open.</param>
    /// <returns>The text.</returns>
    public static string? Of(BetaVideoInfo clip) => clip switch
    {
        { OnlyForUploader: true } =>
            "Only you can see this clip: the file may still say where it was filmed, and that could not be removed. Uploading it again may help.",
        { UnconvertedForUploader: true } =>
            "Only you can see this clip: it could not be converted, so it may not play for others. Please upload it again.",
        { EncodingStatus: BetaVideoEncodingStatus.Failed } => "Couldn't optimize this clip — playing it as it was uploaded.",
        _ => null,
    };
}
