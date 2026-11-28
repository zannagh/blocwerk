// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Services;
using Microsoft.AspNetCore.DataProtection;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>A sign-out ticket names one account, lives two minutes, and means nothing for a principal it doesn't name.</summary>
public sealed class LogoutTicketTests
{
    private readonly ManualClock clock = new(DateTimeOffset.UtcNow);
    private readonly LogoutTicket tickets;

    public LogoutTicketTests() => tickets = new LogoutTicket(new EphemeralDataProtectionProvider(), clock);

    [Fact]
    public void ATicket_IsGoodForItsAccountUntilItExpires()
    {
        var kioskMember = Principal(new Claim("uid", Guid.NewGuid().ToString()));
        var ticket = tickets.Issue(kioskMember);

        Assert.True(tickets.IsValidFor(kioskMember, ticket));
        clock.Advance(LogoutTicket.Ttl + TimeSpan.FromSeconds(1));
        Assert.False(tickets.IsValidFor(kioskMember, ticket));
    }

    [Fact]
    public void ATicket_MeansNothingForAnotherAccount_ATamperedOne_OrAPrincipalThatNamesNobody()
    {
        var alice = Principal(new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Name, "alice"));
        var bob = Principal(new Claim(ClaimTypes.NameIdentifier, "2"), new Claim(ClaimTypes.Name, "bob"));
        var nobody = Principal();

        Assert.False(tickets.IsValidFor(bob, tickets.Issue(alice)));
        Assert.False(tickets.IsValidFor(alice, "not-a-ticket"));
        Assert.False(tickets.IsValidFor(nobody, tickets.Issue(nobody)));
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, "Cookies"));
}
