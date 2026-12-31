// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Detects, outlines and colours the holds of one training photo and stores the result as the model's proposal (once,
/// never changed) and as the first draft. It calls the detector and the outliner directly, on the full photo: the
/// services that enrich a wall's holds need a wall. Both go through the app's recognition gate.
/// </summary>
public sealed class TrainingDetectionRunner(
    RootDbContextFactory dbContextFactory,
    TrainingFileStore store,
    IServiceScopeFactory scopes,
    BlocwerkSettings settings,
    ILogger<TrainingDetectionRunner> logger,
    TimeProvider? time = null,
    RecognitionPreviews? previews = null)
{
    public const string FailedMessage = "The holds could not be detected. Try again later, or mark them yourself.";

    public const string GaveUpMessage = "The holds could not be detected on this photo. Mark them yourself.";

    /// <summary>Runs started for one photo before it is given up, counting runs a restart cut short.</summary>
    public const int MaxAttempts = 3;

    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task RunAsync(Guid projectId, CancellationToken ct)
    {
        if (await ClaimAsync(projectId, ct) is not { } imageFile)
        {
            return;
        }

        // A photo cut from a wall's photo stays that wall's: "only my own runners" switches this off for it.
        if (await SourceIsOwnRunnersOnlyAsync(projectId, ct))
        {
            await FailAsync(projectId, OwnRunnersOnlyException.Text, CancellationToken.None);
            return;
        }

        using var live = previews?.Begin(projectId);
        RecognitionPreviewScope.Open(live);
        try
        {
            var photo = await store.Files.ReadAsync(imageFile, ct)
                ?? throw new FileNotFoundException("The training photo is missing.", imageFile);
            var proposal = await ProposeAsync(photo, ct);
            live?.Saving();

            // A rename or source change saved meanwhile makes the first store lose its token: store again on fresh rows.
            await TrainingConflicts.RetryOnceAsync(async () =>
            {
                await StoreAsync(projectId, proposal, ct);
                return true;
            });
            live?.Done();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // A cancellation that is not the app stopping (a recognition slot that timed out) is a failure like any other.
            logger.LogWarning(ex, "Training project {ProjectId}: detection failed.", projectId);
            await FailAsync(projectId, FailedMessage, CancellationToken.None);
        }
    }

    private async Task<bool> SourceIsOwnRunnersOnlyAsync(Guid projectId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        return await db.TrainingProjects.IgnoreQueryFilters().Where(p => p.Id == projectId && p.SourcePanelId != null)
            .Join(db.WallPanels.IgnoreQueryFilters(), p => p.SourcePanelId, w => w.Id, (_, w) => w.WallId)
            .AnyAsync(wallId => OwnRunnersOnlyWalls.In(db).Contains(wallId), ct);
    }

    private async Task<TrainingLabels> ProposeAsync(byte[] photo, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var detector = scope.ServiceProvider.GetRequiredService<IHoldDetectionService>();
        using var notAWall = OwnRunners.ServerReadScope.NotAWall();
        var detected = await detector.DetectHoldsAsync(photo);
        RecognitionPreviewScope.Current?.Detected(detected, photo);
        IReadOnlyList<HoldOutlineResult>? outlines = null;
        if (detected.Count > 0 && settings.HoldDetection.OutlinesEnabled
            && scope.ServiceProvider.GetService<IHoldOutlineBatch>() is { } outliner)
        {
            outlines = (await LiveOutlines.OutlineAsync(outliner, photo, TrainingProposalBuilder.Seeds(detected), HoldOutlineBatchOptions.Jointly, ct)).Outlines;
        }

        return TrainingProposalBuilder.Build(detected, outlines, photo, TrainingModelInfo.From(settings.HoldDetection));
    }

    /// <summary>Marks a draft waiting for detection as running; null when there is nothing to do.</summary>
    private async Task<string?> ClaimAsync(Guid projectId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var project = await db.TrainingProjects.FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null || project.State != TrainingProjectState.Draft || project.DetectionState == TrainingDetectionState.Done)
        {
            return null;
        }

        if (project.DetectionAttempts >= MaxAttempts)
        {
            project.DetectionState = TrainingDetectionState.Failed;
            project.DetectionError = GaveUpMessage;
            await db.SaveChangesAsync(ct);
            logger.LogWarning("Training project {ProjectId}: detection given up after {Attempts} runs.", projectId, project.DetectionAttempts);
            return null;
        }

        project.DetectionState = TrainingDetectionState.Running;
        project.DetectionError = null;
        project.DetectionAttempts++;
        await db.SaveChangesAsync(ct);
        return project.ImageFile;
    }

    private async Task StoreAsync(Guid projectId, TrainingLabels proposal, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var project = await db.TrainingProjects.FirstOrDefaultAsync(p => p.Id == projectId, ct);

        // Withdrawn or deleted meanwhile: nothing may be written into it.
        if (project is null || project.State != TrainingProjectState.Draft)
        {
            return;
        }

        project.ProposalJson ??= proposal.ToJson();
        var draft = TrainingLabels.Parse(project.DraftJson);
        if (project.SourceWallId is not null)
        {
            // A wall's photo starts from the wall's own holds: the proposal only says what the detector makes of them.
            project.DraftJson = TrainingWallMatcher.Link(draft, TrainingLabels.Parse(project.ProposalJson)).ToJson();
            project.EditStamp++;
        }
        else if (draft.Holds.Count == 0)
        {
            // The first draft is the proposal; a draft the owner already labelled by hand is theirs to keep.
            project.DraftJson = TrainingAreaRules.FirstDraft(TrainingLabels.Parse(project.ProposalJson)).ToJson();
            project.EditStamp++;
        }

        project.DetectionState = TrainingDetectionState.Done;
        project.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    private async Task FailAsync(Guid projectId, string message, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        await db.TrainingProjects.Where(p => p.Id == projectId && p.State == TrainingProjectState.Draft)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.DetectionState, TrainingDetectionState.Failed).SetProperty(p => p.DetectionError, message),
                ct);
    }

    /// <summary>The drafts still waiting for detection, e.g. after a restart cut a run short.</summary>
    public async Task<IReadOnlyList<(Guid ProjectId, Guid OwnerId, bool Guest)>> WaitingAsync(CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var waiting = await db.TrainingProjects
            .Where(p => p.State == TrainingProjectState.Draft
                && (p.DetectionState == TrainingDetectionState.Pending || p.DetectionState == TrainingDetectionState.Running))
            .Select(p => new { p.Id, p.OwnerUserId, p.OwnerGuestId, p.CreatedAt })
            .ToListAsync(ct);
        return [.. waiting.OrderBy(p => p.CreatedAt).Select(p => (p.Id, p.OwnerUserId ?? p.OwnerGuestId ?? p.Id, p.OwnerGuestId != null))];
    }
}
