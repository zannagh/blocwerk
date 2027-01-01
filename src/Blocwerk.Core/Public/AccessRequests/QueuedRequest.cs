// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>One waiting request as read for the queue, before it is decided what of it the admins see.</summary>
internal sealed record QueuedRequest(
    Guid Id,
    Guid UserId,
    string? ShownName,
    string? Note,
    DateTimeOffset CreatedAt,
    DateTimeOffset AccountCreated,
    string DisplayName,
    string? CustomDisplayName,
    bool Told,
    string? Email,
    bool EmailVerified);
