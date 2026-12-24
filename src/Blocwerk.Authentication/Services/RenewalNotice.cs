// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Immutable;

namespace Blocwerk.Authentication.Services;

/// <summary>One session on its way to a new cookie (<see cref="RenewalNotices"/>).</summary>
/// <param name="By">Who announced it and has not taken that back: a save in each of two tabs, or a ticket.</param>
/// <param name="Until">How long it is awaited.</param>
/// <param name="RenewedAs">The session it became, once it did.</param>
/// <param name="SignedOut">Whether the person signed out meanwhile.</param>
internal sealed record RenewalNotice(ImmutableHashSet<Guid> By, DateTimeOffset Until, string? RenewedAs, bool SignedOut);
