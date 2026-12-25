// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A hold manufacturer as the app lists it.</summary>
/// <param name="Id">The manufacturer.</param>
/// <param name="Name">Its name.</param>
public sealed record DeviceHoldManufacturer(Guid Id, string Name);
