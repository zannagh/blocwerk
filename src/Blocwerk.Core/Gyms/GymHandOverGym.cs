// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>A gym as the app admins find it to hand it over.</summary>
/// <param name="Id">The gym.</param>
/// <param name="Name">Its name.</param>
/// <param name="Address">Its address.</param>
/// <param name="IsHidden">Whether it is hidden; a handover leaves that as it is.</param>
/// <param name="Maintainer">Who runs it now; null when that account was deleted.</param>
/// <param name="Helpers">How many others have a role in it.</param>
public sealed record GymHandOverGym(Guid Id, string Name, string Address, bool IsHidden, string? Maintainer, int Helpers);
