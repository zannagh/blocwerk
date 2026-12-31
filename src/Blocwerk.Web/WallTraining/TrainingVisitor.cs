// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Blocwerk.Web.WallTraining;

/// <summary>
/// <see cref="ITrainingVisitor"/> of a request or a circuit. Read once, as <c>KioskContext</c> is: a circuit takes it
/// when it opens, while the connection's request is still at hand.
/// </summary>
public sealed class TrainingVisitor(IHttpContextAccessor accessor) : CircuitHandler, ITrainingVisitor
{
    private bool read;
    private bool guest;
    private string? secret;
    private string? unclaimed;
    private int? acceptedNotice;

    public bool IsGuest
    {
        get
        {
            Read();
            return guest;
        }
    }

    public string? Secret
    {
        get
        {
            Read();
            return secret;
        }
    }

    public string? UnclaimedSecret
    {
        get
        {
            Read();
            return unclaimed;
        }
    }

    public int? AcceptedNotice
    {
        get
        {
            Read();
            return acceptedNotice;
        }
    }

    public void Remember(string newSecret)
    {
        Read();
        secret = newSecret;
        if (accessor.HttpContext is { Response.HasStarted: false } http)
        {
            TrainingGuestCookie.Write(http, newSecret);
        }
    }

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Read();
        return Task.CompletedTask;
    }

    private void Read()
    {
        if (read || accessor.HttpContext is not { } http)
        {
            return;
        }

        read = true;

        // A request that brings its own credentials is never a visitor's, whether they are good or not.
        if (http.Request.Headers.ContainsKey("Authorization") || !TrainingGuestPaths.Allows(http.Request.Path))
        {
            return;
        }

        guest = http.User.Identity?.IsAuthenticated != true;
        if (!guest)
        {
            unclaimed = TrainingGuestCookie.IsDeclined(http) || ApiKeySessionClaims.IsApiKeySession(http.User) ? null : TrainingGuestCookie.Read(http);
            return;
        }

        secret = TrainingGuestCookie.Read(http);
        acceptedNotice = int.TryParse(http.Request.Query["notice"], NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? version
            : null;
    }
}
