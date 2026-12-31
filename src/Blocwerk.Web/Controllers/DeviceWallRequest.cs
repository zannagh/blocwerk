// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Allowances;

namespace Blocwerk.Web.Controllers;

/// <summary>A request for one more wall of your own.</summary>
/// <param name="Id">The request.</param>
/// <param name="Reason">Why, in the person's words.</param>
/// <param name="Status">Pending, Approved or Declined.</param>
/// <param name="CreatedAt">When it was asked.</param>
/// <param name="Answer">Why it was declined, or null.</param>
public sealed record DeviceWallRequest(Guid Id, string Reason, string Status, DateTimeOffset CreatedAt, string? Answer)
{
    /// <summary>The app's shape of <paramref name="request"/>, without what only app admins read.</summary>
    public static DeviceWallRequest From(WallRequestView request) =>
        new(request.Id, request.Reason, request.Status.ToString(), request.CreatedAt, request.Answer);
}
