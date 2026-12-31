// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// Keeps sections closed as the code grows. The owner of a section's row is the gym's owner, so a query past the wall
/// filter that asks for the owner alone lets them into a section as into a home wall. Such a query says
/// <c>OnlyBoards()</c> (or asks for the kind), or its file stands here with the reason why it need not.
/// </summary>
public sealed partial class GymSectionGuardTests
{
    private static readonly string[] OwnerQueriesThatNeedNot =
    [
        "src/Blocwerk.Core/Access/PublicWalls.cs", // the wall's own owner tools, behind PublicWallService's refusal of a section
        "src/Blocwerk.Core/Demo/DemoWallClear.cs", // keeps a made-up person who owns anything
        "src/Blocwerk.Core/Feed/FeedUserFootprint.cs", // where an erased or merged person is told of; opens nothing
        "src/Blocwerk.Core/Feed/FeedUserWalls.cs", // where a changed profile is told; opens nothing
        "src/Blocwerk.Core/Jobs/JobProgressService.cs", // whose jobs are shown; a section has none
        "src/Blocwerk.Core/Jobs/Priority/JobPriorityLookup.cs", // whose priority counts, in sections too; opens nothing
        "src/Blocwerk.Core/Public/AccessRequests/WallAccessRequestService.Admin.cs", // requests to join, which no section takes
        "src/Blocwerk.Core/Public/AccessRequests/WallAccessRequestService.cs", // the same: only public walls are asked for
        "src/Blocwerk.Core/Public/GuestNameParts.cs", // which made-up names are given, in sections too; opens nothing
        "src/Blocwerk.Core/Refresh/WallRefreshProcessor.StaleSessions.cs", // the owner told about an update; a section has none
        "src/Blocwerk.Core/Services/AccountDeletionService.Erase.cs", // to whom a wall's keys go; a section has none
        "src/Blocwerk.Core/Services/AccountDeletionService.Ownership.cs", // moves the walls picked before, without sections
        "src/Blocwerk.Core/Services/AccountMergeService.cs", // sections move to the merged account too, as their gym does
        "src/Blocwerk.Core/Services/ContentReportTargets.cs", // after the filtered read that finds no section
        "src/Blocwerk.Core/Services/PushNotificationService.Geometry.cs", // the owner told about 3D work; a section has none
        "src/Blocwerk.Core/Services/WallService.Create.cs", // the caller's own new wall, by the id their page made
        "src/Blocwerk.Core/Visits/WallVisitService.cs", // refused right after, by SectionGuard
    ];

    private static readonly string[] TiedThroughSomethingElse =
    [
        "ApnsDevice", // a person's own phone, through its key
        "DemoLookOverChoice", // the demo wall alone
        "SectionResetPlan", // a section's date, written only by SettingPlanService, which asks who runs the gym
        "WallCapturePhoto", "WallGeometrySplat", "WallGeometryTexture", "WallMarkerObservation", "WallPanelCrop",
        "WallScan", "WallScanFile", "WallScanMesh", "WallScanZoom",
        "WallUpdateException", "WallUpdateHoldDecision", "WallUpdateNeighbourDecision", "WallUpdateRelocationProposal",
        "WallUpdateReviewAnswer", "WallUpdateShapeProposal",
    ];

    [Fact]
    public void AQueryPastTheFilter_ThatAsksForTheOwner_LeavesSectionsOut()
    {
        var found = Sources()
            .Where(f => Statement().Matches(f.Text).Any(m =>
                (m.Value.Contains("OwnerId", StringComparison.Ordinal) || Unnarrowed().IsMatch(m.Value))
                && !m.Value.Contains("OnlyBoards()", StringComparison.Ordinal)
                && !m.Value.Contains("WallKind.", StringComparison.Ordinal)))
            .Select(f => f.Path).Order(StringComparer.Ordinal);

        Assert.Equal(OwnerQueriesThatNeedNot.Order(StringComparer.Ordinal), found);
    }

    [Fact]
    public void OnlyTheOneCheck_OpensASection()
    {
        var found = Sources().Where(f => f.Text.Contains(".OpenSection(", StringComparison.Ordinal)).Select(f => f.Path);

        Assert.Equal(["src/Blocwerk.Core/Access/GymClimberAccess.cs"], found);
    }

    [Fact]
    public async Task ARowTiedToAWallThroughSomethingElse_IsKnown()
    {
        using var h = new WallTestHarness();
        await using var db = h.CreateContext();

        // The write lock finds a section by WallId or BoulderId. These hang on something else (mostly a photo, a scan or
        // an update of the wall), which no section has; a new type here needs its own answer in SectionWriteInterceptor.
        var found = db.Model.GetEntityTypes()
            .Where(t => t.ClrType != typeof(Wall) && WallReferences.Leads(t)
                && t.FindProperty(WallReferences.WallId) is null && t.FindProperty("BoulderId") is null)
            .Select(t => t.ClrType.Name).Order(StringComparer.Ordinal);

        Assert.Equal(TiedThroughSomethingElse, found);
    }

    // From the set of walls past its filters to the end of the statement.
    [GeneratedRegex(@"(?:\bWalls|Set<Wall>\(\))(?:\s*\.AsNoTracking\(\))?\s*\.IgnoreQueryFilters\(\)[^;]*;")]
    private static partial Regex Statement();

    // Every wall put aside for a later statement, which this test can't follow.
    [GeneratedRegex(@"\.IgnoreQueryFilters\(\)(?:\s*\.AsNoTracking\(\))?;$")]
    private static partial Regex Unnarrowed();

    private static IEnumerable<(string Path, string Text)> Sources()
    {
        var root = FeedBulkSiteScanner.RepoRoot();
        return Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Select(f => (Path: Path.GetRelativePath(root, f).Replace('\\', '/'), Full: f))
            .Where(f => !f.Path.Contains("/Migrations/", StringComparison.Ordinal) && !f.Path.Contains("/obj/", StringComparison.Ordinal))
            .Select(f => (f.Path, File.ReadAllText(f.Full)));
    }
}
