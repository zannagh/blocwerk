// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;

namespace Blocwerk.Core.Tests.Access;

/// <summary>
/// No code that is handed a public-only context lifts its filters: <c>IgnoreQueryFilters()</c> there would open every
/// closed set at once. The files below are the public read path; a file added to it belongs in the list, and a lifted
/// filter needs an entry in the (empty) allow-list with its reason.
/// </summary>
public sealed class PublicPathFilterGuardTests
{
    private static readonly string[] PublicPath =
    [
        "src/Blocwerk.Core/Access/PublicWalls.cs",
        "src/Blocwerk.Core/Public/PublicGuestReader.cs",
        "src/Blocwerk.Core/Public/PublicGuestPage.cs",
        "src/Blocwerk.Web/Access/AnonymousCircuitCapFilter.cs",
        "src/Blocwerk.Core/Assets/Resolution/PublicAssetLookups.cs",
        "src/Blocwerk.Core/Assets/Resolution/PublicScanFiles.cs",
        "src/Blocwerk.Core/Services/ScanView/ScanViewService.cs",
        "src/Blocwerk.Core/Services/ScanView/ScanViewReader.cs",
        "src/Blocwerk.Core/Services/ScanView/ScanViewLiveMesh.cs",
        "src/Blocwerk.Core/Assets/DataDocs/PublicDocumentBuilder.cs",
        "src/Blocwerk.Core/Services/LiveWallHolds.cs",
        "src/Blocwerk.Core/Services/WallStyleQueries.cs",
        "src/Blocwerk.Core/Services/WallHoldTypeQueries.cs",
        "src/Blocwerk.Core/Assets/DataDocs/DocumentPoints.cs",
        "src/Blocwerk.Core/Assets/DataDocs/DataDocumentService.cs",
        "src/Blocwerk.Core/Assets/DataDocs/DataDocumentBuilder.cs",
        "src/Blocwerk.Core/Assets/Resolution/AssetResolver.cs",
        "src/Blocwerk.Core/Assets/Resolution/AssetAccessGate.cs",
        "src/Blocwerk.Core/Assets/Resolution/AssetBlobLookups.cs",
        "src/Blocwerk.Core/Assets/Resolution/PublicPhotoCleaner.cs",
        "src/Blocwerk.Web/Endpoints/PublicAssetResponse.cs",
        "src/Blocwerk.Web/Endpoints/VisitorAvatarEndpoints.cs",
        "src/Blocwerk.Core/Public/PublicPeople.cs",
        "src/Blocwerk.Core/Public/PublicWallList.cs",
        "src/Blocwerk.Web/Endpoints/PublicWallSet.cs",
        "src/Blocwerk.Web/Components/Pages/Public/PublicWallsPage.razor",
        "src/Blocwerk.Core/Public/PublicSetterCredits.cs",
        "src/Blocwerk.Core/Public/VisitHandles.cs",
        "src/Blocwerk.Web/Endpoints/VisitorContentEndpoints.cs",
        "src/Blocwerk.Core/Public/PublicVisitContent.cs",
        "src/Blocwerk.Core/Public/PublicVideoAccess.cs",
        "src/Blocwerk.Core/Services/BetaVideoService.Public.cs",
        "src/Blocwerk.Core/Public/PublicSharingConsent.cs",
    ];

    /// <summary>"file: trimmed line" entries that may lift a filter on the public path, each with a reason beside it.</summary>
    private static readonly HashSet<string> Allowed =
    [
        // Not a read: the one statement that makes a wall private when it changes hands (its owner's account is deleted).
        // It only clears the flag, by wall id, and runs on the erasure's context, never on a public reader's.
        "src/Blocwerk.Core/Access/PublicWalls.cs: var cleared = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId && w.IsPublic)",

        // The owner's change reading back what is stored (owner, flag, demo mark) inside its own transaction, to tell
        // "already so" from "the wall changed hands"; by wall id, on the owner's context, never a public reader's.
        "src/Blocwerk.Core/Access/PublicWalls.cs: var row = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.Id == wallId)",

        // Not a read either: the owner's own change of the flag, by wall id and owner id, in the owner's transaction.
        "src/Blocwerk.Core/Access/PublicWalls.cs: var changed = await db.Walls.IgnoreQueryFilters()",

        // Not a read either: a wall leaves its gym, by wall id, for its owner or an admin of that gym (who need not be a
        // member, so the filter would hide the wall from them), in the caller's transaction. It only ever closes the wall.
        "src/Blocwerk.Core/Access/PublicWalls.cs: var left = await db.Walls.IgnoreQueryFilters()",

        // The owner's own change of who sees the leaderboard, by wall id and owner id, in the owner's transaction.
        "src/Blocwerk.Core/Access/PublicWalls.cs: await db.Walls.IgnoreQueryFilters()",

        // Whether a wall is public by its flag, also while it is updated: a yes or no, no row leaves. Asked for people who
        // came by a link, a visitor link or the feed, on the request's own context, to show them less, never more.
        "src/Blocwerk.Core/Access/PublicWalls.cs: db.Walls.IgnoreQueryFilters().MadePublic().AnyAsync(w => w.Id == wallId && !w.IsDemo);",
        "src/Blocwerk.Core/Access/PublicWalls.cs: db.Walls.IgnoreQueryFilters().SharedWith(shareToken).MadePublic().AnyAsync(w => !w.IsDemo);",

        // The gym's walls that are public through it alone, to note in their logs that they close or open with it; in the app
        // admin's transaction that hides, shows or deletes the gym, never on a public reader's context.
        "src/Blocwerk.Core/Access/PublicWalls.cs: db.Walls.IgnoreQueryFilters().OnlyBoards().Where(w => w.GymId == gymId && !w.IsPublic);",

        // AssetBlobLookups serves members, share links and kiosks on the request's own context, where the wall and its
        // resets are looked up by id past the membership filter (the access gate has decided already). The public path
        // never calls these four: its lookups and its bytes are PublicAssetLookups', on the public-only context.
        "src/Blocwerk.Core/Assets/Resolution/AssetBlobLookups.cs: var row = await db.Walls.IgnoreQueryFilters().AsNoTracking()",
        "src/Blocwerk.Core/Assets/Resolution/AssetBlobLookups.cs: var row = await db.WallResets.IgnoreQueryFilters().AsNoTracking()",
        "src/Blocwerk.Core/Assets/Resolution/AssetBlobLookups.cs: AssetKind.WallPhoto => db.Walls.IgnoreQueryFilters().AsNoTracking()",
        "src/Blocwerk.Core/Assets/Resolution/AssetBlobLookups.cs: AssetKind.ResetPhoto => db.WallResets.IgnoreQueryFilters().AsNoTracking()",

        // Only the reader's own blocks, for a clip in a gym's section and somebody signed in, never on the visitor path: the
        // clip is handed out only once the section opened for them, and only if its author is one the section shows them.
        "src/Blocwerk.Core/Services/BetaVideoService.Public.cs: var clip = db.BetaVideos.IgnoreQueryFilters([BlocwerkDbContext.BlockedFilter]).AsNoTracking().Where(v => v.Id == videoId);",
    ];

    [Fact]
    public async Task APublicAssetsBytes_AreReadOnThePublicOnlyContext_AndGoneOnceTheWallIsPrivate()
    {
        using var f = new AssetRouteFixture();
        await f.SeedAsync();
        f.Caller = null;
        await SetPublicAsync(f, true);
        var asset = await f.Resolver().ResolveAsync(f.Harness.WallId, f.Seeded.Panel, null, default);
        Assert.NotNull(asset);
        Assert.NotNull(await f.Resolver().LoadAsync(asset, default));

        await SetPublicAsync(f, false);

        // The same resolved asset: its bytes are behind the public-only filter too, not only its lookup.
        Assert.Null(await f.Resolver().LoadAsync(asset, default));
    }

    private static async Task SetPublicAsync(AssetRouteFixture f, bool isPublic)
    {
        await using var db = f.Harness.CreateContext();
        (await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstAsync(db.Walls, w => w.Id == f.Harness.WallId)).IsPublic = isPublic;
        await db.SaveChangesAsync();
    }

    [Fact]
    public void NothingOnThePublicReadPath_LiftsAQueryFilter()
    {
        var root = FindRepoRoot();
        var offenders = new List<string>();
        foreach (var relative in PublicPath)
        {
            var file = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(file), $"{relative} moved: update the public path list");
            offenders.AddRange(File.ReadLines(file)
                .Select(l => l.Trim())
                .Where(l => !l.StartsWith("//", StringComparison.Ordinal) && !l.StartsWith('*'))
                .Where(l => l.Contains("IgnoreQueryFilters", StringComparison.Ordinal))
                .Select(l => $"{relative}: {l}")
                .Where(o => !Allowed.Contains(o)));
        }

        Assert.Empty(offenders);
    }

    private static string FindRepoRoot([CallerFilePath] string thisFile = "")
    {
        var dir = new FileInfo(thisFile).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }
}
