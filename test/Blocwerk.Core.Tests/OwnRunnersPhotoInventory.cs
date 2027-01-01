// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests;

/// <summary>
/// Every file that reads a picture's pixels or asks for something to be read, with the number of such places in it and what
/// "only my own runners" means for them. A new one, or one more in a listed file, needs a decision here.
/// </summary>
internal static class OwnRunnersPhotoInventory
{
    /// <summary>A wall's photo, read by one of the wall's own runners: the job waits for it.</summary>
    public const string OwnRunner =
        "Core/Capture/CaptureMarkerDetection.cs=DetectAsync:2 "
        + "Core/Capture/FollowUp/FindHoldProposalsFollowUpStep.cs=DetectAsync:2 "
        + "Core/Capture/ScanImport/ScanPipelineImporter.Holds.cs=DetectAsync:1+DetectHoldsAsync:1+EnrichSafelyAsync:1 "
        + "Core/Capture/ScanImport/ScanPipelineImporter.cs=DetectAsync:1 "
        + "Core/Detection/Enrichment/HoldEnrichmentService.Markers.cs=DetectAsync:1 "
        + "Core/Detection/Enrichment/HoldEnrichmentService.cs=OutlineAsync:4 "
        + "Core/Redetect/RedetectMarkers.cs=DetectAsync:1 "
        + "Core/Runners/RunnerHoldDetection.cs=DetectAsync:1 "
        + "Core/Services/HoldProposalService.cs=DetectAsync:1 "
        + "Core/Services/HoldTexturePlacementService.Plan.cs=OpenPhoto:1+OpenQueued:1 "
        + "Core/Services/InAppCaptureHoldDetector.cs=DetectAsync:1+DetectHoldsAsync:1+SKCodec.Create:1 "
        + "Core/Services/WallBigUpdateService.Alignment.cs=MatchAsync:1+MatchCarry:1+overlapMatcher.Match:1 "
        + "Core/Services/WallBigUpdateService.Evidence3D.cs=OpenPhoto:1 "
        + "Core/Services/WallBigUpdateService.NewTriage.cs=ScoreAsync:2+presenceProbe.Score:1 "
        + "Core/Services/WallBigUpdateService.NewTriageInputs.cs=DetectAsync:1 "
        + "Core/Services/WallBigUpdateService.Relocation.cs=OutlineAsync:1 "
        + "Core/Services/WallBigUpdateService.Removals.cs=ScoreAsync:3+probe.Score:2 "
        + "Core/Services/WallBigUpdateService.StagePanel.cs=DetectHoldsAsync:1+DetectInAppAsync:1+DetectRemoteAsync:1+EnrichSafelyAsync:1 "
        + "Core/Services/WallPanelService.cs=DetectHoldsAsync:1+EnrichSafelyAsync:1+MatchAsync:1 "
        + "Core/Services/WallShapeRecognitionJob.cs=OutlineAsync:1+OutlineInBackgroundAsync:1 "
        + "Core/Geometry/TextureRegistration/PhotoRegistrar.cs=MatchAsync:5+session.Match:1 "
        + "Core/Services/WallBigUpdateService.Looks.cs=ScoreAsync:1 ";

    /// <summary>Not done at all for such a wall: the server has no runner kind for it.</summary>
    public const string SwitchedOff =
        // Colours: the proposer itself reads nothing of such a wall.
        "Core/LookOver/WallLookOverService.Split.cs=colors.PlanAsync:1 "
        + "Core/Services/WallBigUpdateService.ColorProposals.cs=colorProposer.PlanAsync:1 " +
        // Building or re-rendering a 3D view from photos or a video.
        "Core/Capture/CaptureVideoFrameExtractor.cs=CaptureFrameSharpness.Score:1+CaptureToolProcess.RunAsync:2 "
        + "Core/Capture/WallCaptureProcessor.cs=computeClients.Get:1 "
        + "Core/Capture/WallCaptureProcessor.Detect.cs=DetectAsync:1 "
        + "Core/Capture/WallCaptureProcessor.Sfm.cs=computeClients.Get:1 "
        + "Core/Capture/WallCaptureProcessor.SfmHolds.cs=DetectAsync:1 "
        + "Core/Capture/WallCaptureProcessor.Splat.cs=computeClients.Get:2 "
        + "Core/Capture/WallCaptureProcessor.Rerender.cs=computeClients.Get:1 "
        + "Core/Capture/WallCaptureProcessor.Preview.cs=computeClients.Get:1 "
        + "Core/Capture/WallCaptureService.Retrain.cs=computeClients.Get:1 "
        + "Core/Capture/WallCaptureService.Refinish.cs=computeClients.Get:1 "
        + "Core/Recognition/Pull/PullProposer.cs=PullPhoto.TryOpen:1 "
        // Sharpness, colours, pull directions, the close-up, the look comparison, improving existing holds, sorting.
        + "Core/Capture/CapturePhotoSharpness.cs=CaptureFrameSharpness.Score:1 "
        + "Core/Capture/WallCaptureService.Photos.cs=CaptureFrameSharpness.Score:1+SKCodec.Create:1 "
        + "Core/Services/HoldColorProposalService.cs=proposer.PlanAsync:1 "
        + "Core/Services/HoldColorProposer.Photos.cs=HoldPhotoPixels.TryOpen:1 "
        + "Core/Redetect/PanelRedetectService.cs=DetectAsync:1+HoldPhotoPixels.TryOpen:1 "
        + "Core/Redetect/PanelRedetectService.Detect.cs=DetectAsync:1+DetectHoldsAsync:1+EnrichSafelyAsync:1 "
        + "Core/Services/WallService.Create.cs=DetectHoldsAsync:2+EnrichSafelyAsync:1+pullProposer.RunAsync:1 "
        + "Web/Recognition/OnnxPullDirectionModel.cs=newInferenceSession:1 "
        + "Web/Endpoints/WallPanelCloseUpEndpoint.cs=IHybridZoomService:1 "
        + "Core/Services/HybridZoom/HybridZoomRenderer.cs=SKCodec.Create:1 "
        + "Core/Services/HybridZoom/HybridZoomService.cs=IHybridZoomService:1 "
        + "Core/Services/HybridZoom/HybridZoomService.Panel.cs=SKCodec.Create:1 "
        + "Core/Services/HybridZoom/IHybridZoomService.cs=IHybridZoomService:1 "
        + "Core/LookOver/UnchangedLooks.cs=SKBitmap.Decode:1 "
        + "Core/ScanCarry/ScanColour.cs=SKBitmap.Decode:1+SKCodec.Create:1 "
        + "Core/Services/HoldFootprintService.cs=OpenSession:1 "
        + "Core/Services/HoldOutlineUpgradeService.Photos.cs=OpenSession:1 "
        + "Core/Refresh/PanelPhotoPicker.cs=AlignNormalizedAsync:1 "
        // Training photos cut from the wall.
        + "Core/WallTraining/TrainingDetectionRunner.cs=DetectHoldsAsync:1+OutlineAsync:1 "
        + "Core/WallTraining/TrainingProposalBuilder.cs=HoldPhotoPixels.TryOpen:1 ";

    /// <summary>
    /// The plumbing under the two lists above: the guard, the queue wrappers and the shared decoders. Their callers decide.
    /// </summary>
    public const string Plumbing =
        "Core/OwnRunners/GuardedHoldDetection.cs=DetectHoldsAsync:2 "
        + "Core/OwnRunners/GuardedHoldOutlineBatch.cs=OutlineAsync:2 "
        + "Core/OwnRunners/GuardedHoldOutlineService.cs=OpenSession:2 "
        + "Core/OwnRunners/GuardedImageAlignment.cs=AlignAsync:2+AlignNormalizedAsync:2 "
        + "Core/OwnRunners/GuardedMarkerDetection.cs=DetectAsync:2 "
        + "Core/OwnRunners/GuardedPhotoTextureMatcher.cs=OpenPhoto:2 "
        + "Core/Recognition/Remote/CancellableHoldDetection.cs=DetectHoldsAsync:2+DetectInAppAsync:1+DetectRemoteAsync:1 "
        + "Core/Recognition/Remote/QueuedCaptureHoldDetection.cs=DetectAsync:1 "
        + "Core/Recognition/Remote/QueuedHoldDetectionService.cs=DetectHoldsAsync:5+DetectInAppAsync:1+DetectRemoteAsync:2 "
        + "Core/Recognition/Remote/QueuedHoldOutlineBatch.cs=OutlineAsync:3+OutlineInBackgroundAsync:1 "
        + "Core/Recognition/Remote/QueuedMarkerDetectionService.cs=DetectAsync:3 "
        + "Core/Recognition/Remote/QueuedPhotoTextureMatcher.cs=OpenPhoto:2+OpenQueued:1 "
        + "Core/Recognition/Remote/QueuedPhotoTextureSession.cs=MatchAsync:1+OpenPhoto:1 "
        + "Core/Recognition/Live/LiveOutlines.cs=OutlineAsync:3 "
        + "Core/Recognition/Live/LiveHoldColors.cs=HoldPhotoPixels.TryOpen:1 "
        + "Core/Recognition/Pull/PullPhoto.cs=SKCodec.Create:1 "
        + "Core/Holds/Colors/HoldPhotoPixels.cs=SKBitmap.Decode:1 "
        + "Core/Capture/CaptureFrameSharpness.cs=SKCodec.Create:1 "
        + "Core/Capture/CaptureToolProcess.cs=newProcessStartInfo:1 "
        + "Core/Abstractions/HoldEnrichmentServiceExtensions.cs=EnrichSafelyAsync:1 "
        + "Core/Abstractions/ICaptureHoldDetector.cs=DetectAsync:1 "
        + "Core/Capture/ICaptureVideoFrameExtractor.cs=CaptureFrameSharpness.Score:1 "
        + "Core/OwnRunners/GuardedHoldOverlapMatcher.cs=MatchCarry:2 "
        + "Core/Recognition/Remote/PresencePrefetch.cs=ScoreAsync:1 "
        + "Core/Recognition/Remote/QueuedHoldOverlapMatcher.cs=MatchAsync:1+MatchCarry:2 "
        + "Core/Recognition/Remote/QueuedHoldPresenceProbe.cs=ScoreAsync:1 ";

    /// <summary>
    /// Nothing is found out from a wall's photo: a smaller or cut copy to show, a file's format or size, the 3D model's own
    /// geometry, what a compute service can do, or a picture that is not of a wall (avatar, gym plan, product, training upload).
    /// </summary>
    public const string NotALook =
        "Authentication/Services/AvatarImageEncoder.cs=SKBitmap.Decode:1+SKCodec.Create:1 "
        + "Core/Abstractions/IWallVolumeService.cs=DetectAsync:1 "
        + "Core/Services/WallVolumeService.cs=DetectAsync:1 "
        + "Web/Controllers/WallVolumesController.cs=DetectAsync:1 "
        + "Core/CoreServices.cs=IHybridZoomService:1 "
        + "Core/Capture/FfmpegFilterCatalog.cs=CaptureToolProcess.RunAsync:2 "
        + "Core/Capture/GalleryImageCheck.cs=SKCodec.Create:1 "
        + "Core/Capture/HeifCapturePhotoConverter.cs=CaptureToolProcess.RunAsync:1 "
        + "Core/Capture/MarkerlessCaptureSupport.cs=clients.Get:2 "
        + "Core/Capture/Replay/CapturePackageService.Files.cs=computeClients.Get:1 "
        + "Core/Capture/ScanImport/ScanOrthoImage.cs=SKBitmap.Decode:1 "
        + "Core/Capture/WallCapturePipelineOptions.cs=CaptureFrameSharpness.Score:1 "
        + "Core/Capture/WallCaptureService.cs=computeClients.Get:2 "
        + "Core/Capture/WallCaptureService.Limits.cs=computeClients.Get:1 "
        + "Core/EarlierPhotos/GreyPhoto.cs=SKCodec.Create:1 "
        + "Core/Gyms/Map/GymPlanPictureImage.cs=SKCodec.Create:1 "
        + "Core/Helpers/ExifOrientation.cs=SKCodec.Create:1 "
        + "Core/LookOver/LookOverCrops.cs=SKBitmap.Decode:1+SKCodec.Create:1 "
        + "Core/Recognition/Remote/RecognitionParts.cs=SKCodec.Create:1 "
        + "Core/Refresh/CaptureVideoJoiner.cs=CaptureToolProcess.RunAsync:2 "
        + "Core/Runners/SplatQualityOffer.cs=clients.Get:1 "
        + "Core/Services/FfmpegVideoTranscoder.cs=newProcessStartInfo:1 "
        + "Core/Services/HoldPairCrop.cs=SKBitmap.Decode:1 "
        + "Core/Services/HoldProducts/HoldProductImage.cs=SKBitmap.Decode:1+SKCodec.Create:2 "
        + "Core/Services/HoldProducts/Shapes/GlbTexture.cs=SKBitmap.Decode:1+SKCodec.Create:1 "
        + "Core/Services/ImageRendition.cs=SKBitmap.Decode:1+SKCodec.Create:2 "
        + "Core/Services/OverlapSeedLoader.cs=SKCodec.Create:1 "
        + "Core/Services/PanelCrop/PanelCropImage.cs=SKBitmap.Decode:1+SKCodec.Create:2 "
        + "Core/Services/RingCrop.cs=SKBitmap.Decode:1 "
        + "Core/WallTraining/Bundles/BundleImagePainter.cs=SKBitmap.Decode:1 "
        + "Core/WallTraining/Bundles/TrainingReviewThumbnail.cs=SKBitmap.Decode:1 "
        + "Core/WallTraining/Export/ExportFramer.cs=SKBitmap.Decode:1+SKCodec.Create:1 "
        + "Core/WallTraining/TrainingImageIntake.cs=CaptureFrameSharpness.Score:1+SKCodec.Create:1 "
        + "Web/Components/Pages/Walls/BrowserWallPhoto.cs=SKCodec.Create:1 ";
}
