// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>An account that may not ask a wall again, as the wall's admins see it. Never its e-mail, never its id.</summary>
/// <param name="Id">The blocked request.</param>
/// <param name="Name">
/// The account's name when the person was told it would be shown or it shares its info on public walls, otherwise a line saying it keeps it private: the name typed for
/// the request is deleted with the decision.
/// </param>
/// <param name="AccountAgeDays">How many days ago the account was made.</param>
/// <param name="BlockedAt">When an admin blocked it.</param>
public sealed record BlockedRequesterItem(Guid Id, string Name, int AccountAgeDays, DateTimeOffset? BlockedAt);
