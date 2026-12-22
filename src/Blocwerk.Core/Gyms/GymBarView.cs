// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>A bar from a gym's sections, for the gym's admins. It holds no account.</summary>
/// <param name="Id">The bar's own number.</param>
/// <param name="Name">The person's name if they share their info in gyms, else null.</param>
/// <param name="FromKind">What kind of thing it was set for, or null when that is not known.</param>
/// <param name="Since">Since when.</param>
public sealed record GymBarView(Guid Id, string? Name, ReportTargetKind? FromKind, DateTimeOffset Since);
