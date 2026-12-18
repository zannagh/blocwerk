// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>One pending request as the wall's admins see it. Never the requester's e-mail, never their id.</summary>
/// <param name="Id">The request.</param>
/// <param name="Name">
/// The requester's name when their account shares its info on public walls; otherwise the name they chose to show
/// (<see cref="NameIsTheirOwnChoice"/>), or a line saying they keep it private.
/// </param>
/// <param name="NameIsTheirOwnChoice">True when <paramref name="Name"/> is what the requester typed for this request.</param>
/// <param name="AccountAgeDays">How many days ago the requester's account was made.</param>
/// <param name="Note">The requester's note, or null.</param>
/// <param name="CreatedAt">When they asked.</param>
public sealed record AccessRequestItem(
    Guid Id, string Name, bool NameIsTheirOwnChoice, int AccountAgeDays, string? Note, DateTimeOffset CreatedAt);
