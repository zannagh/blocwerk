// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Kiosk;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Visits;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Blocwerk.Web.State;

/// <summary>
/// Re-checks a 3D view session's grant every <see cref="Interval"/> while its circuit is open: when the member has left
/// the wall or the device key the session was made with is revoked or expired (<see cref="VisitGrantCheck"/>), the
/// visit ends at once, so the circuit's later reads see nothing, and the page reloads into a plain anonymous one.
/// </summary>
public sealed class View3DCircuitWatchdog(
    IKioskContext kioskContext,
    VisitGrantCheck grantCheck,
    NavigationManager navigation,
    ILogger<View3DCircuitWatchdog> logger) : CircuitHandler, IDisposable
{
    /// <summary>How often the grant is checked again.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly CancellationTokenSource shutdown = new();

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (kioskContext is KioskContext context
            && KioskViewing.IsVisitor(context)
            && context.VisitorScope == WallVisitScope.View3D
            && context.CurrentVisit is { } grant)
        {
            _ = WatchAsync(context, grant, shutdown.Token);
        }

        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        shutdown.Cancel();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        shutdown.Cancel();
        shutdown.Dispose();
    }

    private async Task WatchAsync(KioskContext context, VisitGrant grant, CancellationToken ct)
    {
        await Task.Yield();
        using var timer = new PeriodicTimer(Interval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (await grantCheck.IsLiveAsync(grant, ct))
                {
                    continue;
                }

                End(context, grant);
                return;
            }
        }
        catch (OperationCanceledException)
        {
            // The circuit closed.
        }
        catch (Exception ex)
        {
            // Fail closed: a check that cannot run ends the view rather than keeping it.
            logger.LogWarning(ex, "3D view re-check failed for wall {WallId}; ending the view", grant.WallId);
            End(context, grant);
        }
    }

    private void End(KioskContext context, VisitGrant grant)
    {
        context.EndVisit();
        logger.LogInformation("3D view session on wall {WallId} ended: its grant no longer stands", grant.WallId);
        try
        {
            navigation.NavigateTo(navigation.Uri, forceLoad: true);
        }
        catch (Exception ex)
        {
            // The visit is already ended for every later read; the reload is a courtesy.
            logger.LogDebug(ex, "Could not reload the ended 3D view on wall {WallId}", grant.WallId);
        }
    }
}
