// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>Somebody barred from a gym's sections, for the gym's admins.</summary>
/// <param name="UserId">The person.</param>
/// <param name="Name">Their name, or the placeholder of a hidden account.</param>
/// <param name="Since">Since when.</param>
public sealed record GymBarView(Guid UserId, string Name, DateTimeOffset Since);
