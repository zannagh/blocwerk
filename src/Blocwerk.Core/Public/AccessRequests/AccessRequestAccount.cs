// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>What a wall's admins would see of the caller's account when they ask to join.</summary>
/// <param name="Name">The account's name.</param>
/// <param name="Email">The account's e-mail address; null when it has none.</param>
public sealed record AccessRequestAccount(string Name, string? Email)
{
    /// <summary>Gets a value indicating whether the address is confirmed.</summary>
    public bool EmailConfirmed { get; init; }
}
