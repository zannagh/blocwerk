// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The clips of a boulder as its page read them.</summary>
/// <param name="BoulderId">Whose clips they are.</param>
/// <param name="Items">The clips.</param>
public sealed record BetaVideosRead(Guid BoulderId, IReadOnlyList<BetaVideoInfo> Items)
{
    /// <summary>
    /// Reads the clips the viewer may see. Without an account only the wall's share link has a read path. That is also the
    /// resting state of a kiosk tablet with nobody picked: no clips there, and no error on every boulder.
    /// <para>
    /// With an account the ordinary list comes first, so that a stale token in the address never costs a member their own list
    /// (enhanced navigation keeps route parameters, and the last-page cookie can restore a /shared/ link). It is empty for
    /// somebody signed in who is no member and came by the link: they get the link's list.
    /// </para>
    /// </summary>
    /// <param name="service">Where the clips are read.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="shareToken">The wall's share token on the share path.</param>
    /// <param name="isAnonymous">Whether nobody is signed in.</param>
    /// <returns>The clips.</returns>
    public static async Task<List<BetaVideoInfo>> ForViewerAsync(IBetaVideoService service, Guid boulderId, string? shareToken, bool isAnonymous)
    {
        var shared = !string.IsNullOrEmpty(shareToken);
        var own = isAnonymous ? [] : await service.GetVideosAsync(boulderId);
        return own.Count == 0 && shared ? await service.GetVideosByShareTokenAsync(boulderId, shareToken!) : own;
    }
}
