// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Demo;

/// <summary>
/// Which of a wall's tables a demo copy (<see cref="DemoWallCopy"/>) takes over and which it leaves behind on purpose.
/// Every table that hangs off a wall is in exactly one list: a test walks the data model and fails on a new table until
/// somebody decides which it is. Within a copied table only the columns the copy names go over (no row is cloned
/// whole), so a new column stays behind until it is added there; the same test pins every user, text, JSON and time
/// column of a copied table, so a new one fails it until somebody decides whether it goes over.
/// </summary>
public static class DemoWallCopyPlan
{
    /// <summary>Copied, with every person in them replaced by a pseudonym.</summary>
    public static readonly IReadOnlySet<Type> Copied = new HashSet<Type>
    {
        typeof(Wall), typeof(WallSegment), typeof(WallStyle), typeof(WallHoldType),
        typeof(WallPanel), typeof(Hold), typeof(HoldLink),
        typeof(Boulder), typeof(BoulderHold), typeof(BoulderSetter),

        // The pseudonymous numbers: type, stars and time only.
        typeof(Attempt), typeof(BoulderRating),

        // The 3D view and the scan view of the active model and the live panels, naming the same stored files.
        typeof(WallGeometryModel), typeof(WallGeometryTexture), typeof(WallGeometrySplat),
        typeof(WallScanMesh), typeof(WallScanZoom), typeof(WallScanFile),
    };

    /// <summary>Not copied but made new: the demo owner and the pseudonyms, with a name and nothing else.</summary>
    public static readonly IReadOnlySet<Type> MadeNew = new HashSet<Type> { typeof(User) };

    /// <summary>Never copied.</summary>
    public static readonly IReadOnlySet<Type> Dropped = new HashSet<Type>
    {
        // People and what they write, film or upload: free text names people, clips and photos show them.
        typeof(BoulderComment), typeof(BetaVideo), typeof(WallImage), typeof(GradeProposal), typeof(GradeVote), typeof(GradeDiscussion), typeof(GradeDiscussionMessage), typeof(BoulderStyleVote),
        typeof(BoulderFavorite), typeof(SectionResetPlan),

        // Names and links a wall's editors typed for products: the demo shows the shared ones.
        typeof(WallHoldProduct), typeof(HoldProductModel),
        typeof(BoulderProject), typeof(ClimbingSession), typeof(ActivityLogEntry), typeof(WallFormerGuest), typeof(WallAccessRequest),
        typeof(ContentReport),

        // The climbers' own records that name the wall: Health workouts, training, outdoor ticks, phones.
        typeof(Activity), typeof(HangboardSession), typeof(PullupSession), typeof(ExternalAscent), typeof(GymAscent), typeof(ApnsDevice),

        // Access: nobody joins, visits, pairs a device with or runs jobs for the demo.
        typeof(WallMember), typeof(ApiKey), typeof(WallVisitLink), typeof(GpuRunnerWall), typeof(GpuRunnerApproval),
        typeof(GpuRunnerFailure), typeof(GpuJob),

        // The owner's agreement to training photos is for their own wall, not for a copy of it.
        typeof(WallTrainingConsent),

        // History: older generations, resets, updates, their reviews and the change journal.
        typeof(HoldGenerationLink), typeof(BoulderHoldMove), typeof(WallReset), typeof(WallRemovedPhoto), typeof(WallChange),
        typeof(WallUpdateSession), typeof(WallUpdateHoldDecision), typeof(WallUpdateNeighbourDecision),
        typeof(WallUpdateRecord), typeof(WallUpdateRelocationProposal), typeof(WallUpdateReviewAnswer),
        typeof(WallUpdateShapeProposal), typeof(WallUpdateException), typeof(WallRefresh),

        // Work in progress on the source: proposals, look-over, detection runs, marker planning and suggestions.
        typeof(HoldProposal), typeof(HoldLinkSuggestion), typeof(HoldDuplicateDismissal), typeof(HoldPlacementRun),
        typeof(HoldOutlineUpgradeRun), typeof(RecognitionJob), typeof(WallLookOverFinding), typeof(WallMarkerPlan),
        typeof(WallMarkerObservation), typeof(WallPanelCrop), typeof(WallTemperatureReading),

        // The app admin's look-over choices for the demo itself: kept per demo wall, applied by every copy, never copied.
        typeof(DemoLookOverChoice),

        // Captures and scans (their photos and videos show people), and the volumes the 3D view's editors place.
        typeof(WallCapture), typeof(WallCapturePhoto), typeof(WallScan), typeof(WallVolume),
    };
}
