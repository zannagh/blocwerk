// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>One person on the caller's block list.</summary>
/// <param name="UserId">The blocked person.</param>
/// <param name="Name">Their display name.</param>
/// <param name="BlockedAt">When the caller blocked them.</param>
public sealed record BlockedPerson(Guid UserId, string Name, DateTimeOffset BlockedAt);
