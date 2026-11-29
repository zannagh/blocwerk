// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Access;

/// <summary>
/// Refuses a read-only guest every write route of their wall before the route runs: any method but GET, HEAD and
/// OPTIONS whose route names the wall (<see cref="RouteWalls"/>), unless the endpoint carries
/// <see cref="AllowGuestAttribute"/>. The same rule as <see cref="GuestWriteInterceptor"/>, which also covers the web's
/// own pages and the routes that name the wall in their body; this one answers early and with one 403.
/// </summary>
public sealed class GuestWriteMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ICurrentUserService currentUser, IDbContextFactory<BlocwerkDbContext> contexts)
    {
        if (Applies(context) && await IsGuestWriteAsync(context, currentUser, contexts))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            // Marked permanent, so a client's offline queue drops the entry instead of sending it again.
            await context.Response.WriteAsJsonAsync(new OfflineActionError(GuestReadOnlyException.Refusal, true), context.RequestAborted);
            return;
        }

        await next(context);
    }

    private static bool Applies(HttpContext context)
    {
        var method = context.Request.Method;
        return !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method)
               && context.GetEndpoint() is { } endpoint
               && endpoint.Metadata.GetMetadata<AllowGuestAttribute>() is null
               && RouteWalls.Names.Any(context.Request.RouteValues.ContainsKey);
    }

    private static async Task<bool> IsGuestWriteAsync(
        HttpContext context,
        ICurrentUserService currentUser,
        IDbContextFactory<BlocwerkDbContext> contexts)
    {
        // Nobody signed in is not a guest member; the route's own authorization answers them.
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        Guid userId;
        try
        {
            userId = (await currentUser.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }

        await using var db = await contexts.CreateDbContextAsync(context.RequestAborted);
        var walls = await RouteWalls.OfAsync(db, context.Request.RouteValues, context.RequestAborted);
        var named = walls.ToArray();
        return named.Length > 0 && await GuestAccess.GuestWalls(db, userId).AnyAsync(id => named.Contains(id), context.RequestAborted);
    }
}
