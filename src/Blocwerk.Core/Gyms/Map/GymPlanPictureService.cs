// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Map;

/// <inheritdoc />
/// <remarks>
/// It leaves a gym's draft and its log alone and logs no account: nothing keeps who put a picture there. Only a gym nobody has
/// drawn yet gets its first, empty draft here, without a person.
/// </remarks>
public sealed class GymPlanPictureService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<GymPlanPictureService> logger,
    IKioskContext? kiosk = null,
    ICapturePhotoConverter? converter = null) : IGymPlanPictureService
{
    /// <summary>The largest upload.</summary>
    public const int MaxBytes = 12 * 1024 * 1024;

    public const string TooLargeMessage = "A picture can be at most 12 MB.";

    public const string NoFloorMessage = "Save the map first, then add the picture to one of its floors.";

    /// <inheritdoc />
    public async Task PutAsync(Guid gymId, Guid floorId, byte[] upload, CancellationToken ct = default)
    {
        // Decide first, read the picture second.
        await using var db = await OpenAsync(gymId, ct);
        if (upload.Length > MaxBytes)
        {
            throw new UserFacingException(TooLargeMessage);
        }

        var content = await GymPlanPictureImage.PrepareAsync(upload, converter, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(db, gymId, ct);
        if (await GymMapReads.PlanAsync(db, gymId, ct) is null)
        {
            // Nobody has drawn yet: the empty map with this floor begins here. It names nobody, so it does not say who put the picture there.
            db.GymPlans.Add(new GymPlan { GymId = gymId, Draft = GymMapJson.Write(GymMapService.Empty(floorId)), Revision = 1 });
            await db.SaveChangesAsync(ct);
        }

        var floors = await FloorsAsync(db, gymId, ct);
        if (!floors.Contains(floorId))
        {
            throw new UserFacingException(NoFloorMessage);
        }

        var picture = await db.GymPlanPictures.FirstOrDefaultAsync(p => p.GymId == gymId && p.FloorId == floorId, ct);
        if (picture is null)
        {
            await MakeRoomAsync(db, gymId, floors, ct);
            picture = new GymPlanPicture { GymId = gymId, FloorId = floorId, Content = content, ContentType = GymPlanPictureImage.ContentType };
            db.GymPlanPictures.Add(picture);
        }

        (picture.Content, picture.ContentType, picture.UpdatedAt) = (content, GymPlanPictureImage.ContentType, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Map picture of floor {FloorId} of gym {GymId} stored", floorId, gymId);
    }

    /// <inheritdoc />
    public async Task<byte[]?> GetAsync(Guid gymId, Guid floorId, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(gymId, ct);
        return await db.GymPlanPictures.Where(p => p.GymId == gymId && p.FloorId == floorId).Select(p => p.Content).FirstOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public async Task RemoveAsync(Guid gymId, Guid floorId, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(gymId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(db, gymId, ct);
        await db.GymPlanPictures.Where(p => p.GymId == gymId && p.FloorId == floorId).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Map picture of floor {FloorId} of gym {GymId} removed", floorId, gymId);
    }

    // The floors of the draft and of the published map.
    private static async Task<HashSet<Guid>> FloorsAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        var plan = await GymMapReads.PlanAsync(db, gymId, ct);
        var draft = plan?.Draft is { } json ? GymMapJson.Read(json) : null;
        var published = await GymMapReads.VersionAsync(db, gymId, plan?.PublishedNumber, ct);
        return [.. (draft?.Floors ?? []).Concat(published?.Floors ?? []).Select(f => f.Id)];
    }

    // Floors that were drawn over and never published could pile pictures up; at twice the floors of a map those go.
    private static async Task MakeRoomAsync(BlocwerkDbContext db, Guid gymId, HashSet<Guid> floors, CancellationToken ct)
    {
        if (await db.GymPlanPictures.CountAsync(p => p.GymId == gymId, ct) >= GymMapRules.MaxFloors * 2)
        {
            await db.GymPlanPictures.Where(p => p.GymId == gymId && !floors.Contains(p.FloorId)).ExecuteDeleteAsync(ct);
        }
    }

    // The gym's lock, as for every change of its map; the role is asked about again after it.
    private static async Task LockAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        if (!await GymClimberAccess.RunsGymAsync(db, gymId, db.CurrentUserId, ct))
        {
            throw new UnauthorizedAccessException(GymMapService.NotAllowed);
        }
    }

    private async Task<BlocwerkDbContext> OpenAsync(Guid gymId, CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "A gym's map");
        var user = await currentUser.GetCurrentUserAsync();
        TermsGuard.EnsureAccepted(user, kiosk);
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        try
        {
            return await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct)
                ? db
                : throw new UnauthorizedAccessException(GymMapService.NotAllowed);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
