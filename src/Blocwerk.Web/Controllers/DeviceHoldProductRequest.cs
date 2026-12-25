// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The product to find or make, by its names.</summary>
public sealed class DeviceHoldProductRequest
{
    /// <summary>The manufacturer's name.</summary>
    public string? Manufacturer { get; set; }

    /// <summary>The product's name.</summary>
    public string? Name { get; set; }
}
