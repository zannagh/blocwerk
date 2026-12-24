// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using Blocwerk.Core.Assets.Manifest;
using Blocwerk.Core.Assets.Resolution;

namespace Blocwerk.Core.Tests;

/// <summary>The other way to a clip's preview, by its hash, and the list that names the hashes: the same people as for the clip.</summary>
public sealed class BetaVideoPreviewByHashTests
{
    [Theory]
    [InlineData(ClipStates.Converted, true, true, true)]
    [InlineData(ClipStates.FailedButClean, false, true, true)]
    [InlineData(ClipStates.OldReady, false, true, false)]
    [InlineData(ClipStates.OldFailed, false, true, false)]
    [InlineData(ClipStates.RefusedFailed, false, false, false)]
    [InlineData(ClipStates.RefusedReady, false, false, false)]
    public async Task ItIsFoundAndListed_ForWhoeverMayHaveTheClip(string state, bool shareLink, bool member, bool memberOnTablet)
    {
        using var h = new WallTestHarness();
        var clip = await OldClips.AddAsync(h);
        await ClipStates.PutAsync(h, clip, state);
        var sha = (await OldClips.RowAsync(h, clip)).ThumbnailSha256!;
        await using var db = h.CreateContext();

        async Task<bool> FoundAsync(AssetAccess access, bool ownDevice) =>
            await AssetBlobLookups.VideoThumbnailAsync(db, h.WallId, sha, access, ownDevice, default) is not null;
        async Task<bool> ListedAsync(ManifestAudience audience) =>
            (await ManifestVideoEntries.ThumbnailsAsync(db, h.WallId, audience, default)).Count > 0;

        Assert.Equal(
            (shareLink, member, memberOnTablet),
            (await FoundAsync(AssetAccess.ShareToken, false), await FoundAsync(AssetAccess.Member, true), await FoundAsync(AssetAccess.Member, false)));
        Assert.Equal((shareLink, member), (await ListedAsync(ManifestAudience.ShareToken), await ListedAsync(ManifestAudience.Member)));
    }

    /// <summary>The public pages and the gyms show clips to strangers in several places; none may take "Ready" for "clean".</summary>
    [Fact]
    public void NothingForStrangers_AsksForAReadyClip_WithoutAskingForACleanOne()
    {
        const string ready = "EncodingStatus == BetaVideoEncodingStatus.Ready";
        var core = Path.Combine(RepoRoot(), "src", "Blocwerk.Core");
        var asking = new[] { "Public", "Gyms" }
            .SelectMany(folder => Directory.GetFiles(Path.Combine(core, folder), "*.cs", SearchOption.AllDirectories))
            .SelectMany(File.ReadAllLines)
            .Where(l => l.Contains(ready, StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(asking);
        Assert.All(asking, l => Assert.Contains(ready + " && v.MetadataRemovedAt != null", l));
    }

    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));
}
