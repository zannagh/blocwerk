// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Blocwerk.Web.Controllers;

/// <summary>What every companion app call on one boulder shares: the caller, the boulder and the service's refusals.</summary>
internal static class DeviceBoulderCall
{
    /// <summary>Runs <paramref name="action"/> for a member of the wall the boulder is on; anybody else gets 404.</summary>
    /// <param name="contexts">The database.</param>
    /// <param name="currentUser">Who calls.</param>
    /// <param name="boulders">Finds the boulder.</param>
    /// <param name="wallId">The wall of the route.</param>
    /// <param name="boulderId">The boulder of the route.</param>
    /// <param name="action">The call itself.</param>
    /// <param name="ct">Cancels the call.</param>
    public static async Task<IActionResult> RunAsync(
        IDbContextFactory<BlocwerkDbContext> contexts,
        ICurrentUserService currentUser,
        IBoulderService boulders,
        Guid wallId,
        Guid boulderId,
        Func<DeviceBoulderContext, Task<IActionResult>> action,
        CancellationToken ct)
    {
        try
        {
            var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
            if (caller is not { IsMember: true } || await boulders.GetBoulderAsync(boulderId) is not { } boulder || boulder.WallId != wallId)
            {
                return new NotFoundResult();
            }

            return await action(new DeviceBoulderContext(caller, boulder));
        }
        catch (Exception ex) when (DeviceBoulderActionRefusal.From(ex) is { } refusal)
        {
            return refusal;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log.Error(ex, "Device boulder action failed for boulder {BoulderId}", boulderId);
            return DeviceWallRefusal.Refused(StatusCodes.Status500InternalServerError, "The change could not be saved.");
        }
    }
}
