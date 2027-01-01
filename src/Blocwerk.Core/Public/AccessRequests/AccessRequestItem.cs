// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>One pending request as the wall's admins see it; never the requester's id.</summary>
/// <param name="Id">The request.</param>
/// <param name="Name">
/// The account's name when the requester was told it would be shown, or shares its info on public walls; otherwise the name they chose to show
/// (<see cref="NameIsTheirOwnChoice"/>), or a line saying they keep it private.
/// </param>
/// <param name="NameIsTheirOwnChoice">True when <paramref name="Name"/> is what the requester typed for this request.</param>
/// <param name="AccountAgeDays">How many days ago the requester's account was made.</param>
/// <param name="Note">The requester's note, or null.</param>
/// <param name="CreatedAt">When they asked.</param>
public sealed record AccessRequestItem(
    Guid Id, string Name, bool NameIsTheirOwnChoice, int AccountAgeDays, string? Note, DateTimeOffset CreatedAt)
{
    /// <summary>Gets the requester's address; null when they have none or were not told it would be shown.</summary>
    public string? Email { get; init; }

    /// <summary>Gets a value indicating whether <c>email</c> is confirmed.</summary>
    public bool EmailConfirmed { get; init; }
}
