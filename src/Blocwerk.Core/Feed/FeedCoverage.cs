// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Feed;

/// <summary>
/// The reviewed classification of every wall- or boulder-scoped entity the feed does not map (design §5.3, model coverage
/// guard). An entity with a <c>WallId</c> or <c>BoulderId</c> is either mapped (<see cref="FeedMappers"/>), excluded here
/// with a reason, or pending here with the PR that maps it. The guard test fails for anything else, so a new entity
/// cannot be added without deciding whether viewers see it change.
/// </summary>
public static class FeedCoverage
{
    /// <summary>Gets the entities that are deliberately not in the feed, with why.</summary>
    public static IReadOnlyDictionary<Type, string> ReviewedExcluded { get; } = new Dictionary<Type, string>
    {
        [typeof(BoulderStyleVote)] = "votes on a gym boulder's styles; no page follows them live",
        [typeof(SectionResetPlan)] = "a gym section's next reset date; no page follows it live",
        [typeof(ApiKey)] = "credentials, managed on the owner's settings page; no wall view shows them",
        [typeof(ContentReport)] = "moderation queue for admins, read on demand; no wall view shows it",
        [typeof(WallVisitLink)] = "one-time visitor links: only their hash is stored, and no wall view lists them",
        [typeof(WallAccessRequest)] = "requests to join a public wall, read by the wall's admins on demand; no wall view shows them",
        [typeof(WallFormerGuest)] ="who left a wall as a guest, read only when they join again; no view shows it",
        [typeof(WallHoldProduct)] = "a wall's own version of a product: its writes append the wall.resync themselves, as catalogue writes do",
        [typeof(HoldProductModel)] = "a product's 3D shape: its writes append the wall.resync themselves, as catalogue writes do",
        [typeof(GpuJob)] = "job queue (GpuJobQueue); progress goes through IWallPulse, results land on mapped rows",
        [typeof(GpuRunnerApproval)] = "runner administration, not a wall view",
        [typeof(GpuRunnerFailure)] = "runner administration, not a wall view",
        [typeof(GpuRunnerWall)] = "runner administration, not a wall view",
        [typeof(RecognitionJob)] = "job queue (RecognitionQueue); its caller awaits the result and writes mapped rows",
        [typeof(WallCapture)] = "capture workflow (unpublished until promoted; the promote writes mapped rows)",
        [typeof(HoldOutlineUpgradeRun)] = "job state; its outline changes are Hold rows",
        [typeof(HoldPlacementRun)] = "job state; its placements are Hold rows",
        [typeof(WallLookOverFinding)] = "look-over answers and settle (update-procedure workflow)",
        [typeof(WallMarkerPlan)] = "marker planner, an editor tool",
        [typeof(DemoLookOverChoice)] = "the app admin's look-over of a demo, read only by its page; a save refreshes the demo, "
            + "which writes the one wall.resync",
        [typeof(WallRefresh)] = "refresh workflow and summary (update procedure)",
        [typeof(WallUpdateRecord)] = "undo record of a wall update (update procedure); an undo writes mapped rows",
        [typeof(WallUpdateSession)] = "update-session state (update procedure)",
        [typeof(HoldProposal)] = "shape proposals, an editor workflow; accepting one changes Hold rows",
        [typeof(HoldLinkSuggestion)] = "link suggestions, an editor workflow; accepting one writes HoldLink rows",
        [typeof(HoldDuplicateDismissal)] = "editor bookkeeping of dismissed duplicate pairs",
        [typeof(WallReset)] = "written by the promote, inside its FeedScope, in the save that moves Wall.CurrentGeneration (wall.updated), "
            + "and by the removal of an earlier photo, which appends its own rows (wall.manifest, wall.updated)",
        [typeof(WallRemovedPhoto)] = "hashes of removed photos, written once with the removal's own rows (wall.manifest, wall.updated); "
            + "devices read them from the wall's manifest",
        [typeof(HoldGenerationLink)] = "lineage is written with the holds it links (carry, merge repoint, delete tombstone), whose hold rows evict the same sets",
        [typeof(WallTrainingConsent)] = "the owner's agreement to training photos, read only by the owner's own settings",
        [typeof(WallTemperatureReading)] = "sensor telemetry every few minutes; the wall card polls it, and no viewer's state depends on a sample",
        [typeof(Activity)] = "a user's own training activity (ascents grouped by time gap), derived from their attempts; no "
            + "wall view shows it, and the attempt's tick.mine already tells the user's devices",
        [typeof(ClimbingSession)] = "a user's own check-in at a wall or in a gym, read only by themselves (/api/me/sessions, their session "
            + "state); no other viewer of the wall sees it",
    };

    /// <summary>Gets the user-visible entities whose mapper has not landed yet, with the PR that brings it.</summary>
    public static IReadOnlyDictionary<Type, string> Pending { get; } = new Dictionary<Type, string>
    {
    };
}
