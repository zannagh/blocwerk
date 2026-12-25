// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Blocwerk.Web.Access;

/// <summary>
/// Counts the codes to new addresses a page asks for (<see cref="SignupCodeBuckets"/>). A circuit has no request per event,
/// so the address is kept from the one that made this scope, as <see cref="CircuitCodeEntryBudget"/> does.
/// </summary>
/// <param name="requests">The request in progress when the scope starts.</param>
/// <param name="buckets">The buckets.</param>
/// <param name="logger">The log, for an alert.</param>
public sealed class CircuitSignupCodeLimit(
    IHttpContextAccessor requests,
    SignupCodeBuckets buckets,
    ILogger<CircuitSignupCodeLimit> logger)
    : CircuitHandler, ISignupCodeLimit
{
    private readonly System.Net.IPAddress? address = requests.HttpContext?.Connection.RemoteIpAddress;

    /// <inheritdoc />
    public EmailVerificationStatus? Refusal(EmailVerificationPurpose purpose)
    {
        if (purpose == EmailVerificationPurpose.PasswordReset)
        {
            return null;
        }

        // The address first: one that is refused takes nothing from the bucket over all.
        if (!buckets.TryTakeForNetwork(address))
        {
            LimitNotice.Reached(logger, "codes to new addresses from one network");
            return EmailVerificationStatus.TooManyFromNetwork;
        }

        // Only sign-ups count over all, so while those are full a signed-in person can still change an address.
        if (purpose == EmailVerificationPurpose.Signup && !buckets.TryTakeOfAll())
        {
            LimitNotice.Reached(logger, "sign-up codes over all");
            return EmailVerificationStatus.TooManySignups;
        }

        return null;
    }
}
