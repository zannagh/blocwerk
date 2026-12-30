// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>Somebody barred from a gym's sections, as the companion app reads it. It holds no account.</summary>
/// <param name="Id">The bar.</param>
/// <param name="Name">The person's name if they share their info in gyms, else null.</param>
/// <param name="FromKind">What it was set for: Comment, BetaVideo, Boulder or DisputeMessage; null when that is not known.</param>
/// <param name="Since">Since when.</param>
public sealed record DeviceGymBar(Guid Id, string? Name, string? FromKind, DateTimeOffset Since)
{
    /// <summary>The app's shape of <paramref name="view"/>.</summary>
    public static DeviceGymBar From(GymBarView view) => new(view.Id, view.Name, view.FromKind?.ToString(), view.Since);
}
