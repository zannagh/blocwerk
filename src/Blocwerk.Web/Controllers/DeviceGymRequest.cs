// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/gyms</c> and <c>PUT /api/v1/gyms/{gymId}</c>.</summary>
public sealed class DeviceGymRequest
{
    /// <summary>The gym's name, at most 256 characters.</summary>
    public string? Name { get; set; }

    /// <summary>Gym (the default). Crag is refused for now.</summary>
    public string? Kind { get; set; }

    /// <summary>Street and town, at most 512 characters.</summary>
    public string? Address { get; set; }

    /// <summary>Optional; only together with <see cref="Longitude"/>.</summary>
    public double? Latitude { get; set; }

    /// <summary>Optional; only together with <see cref="Latitude"/>.</summary>
    public double? Longitude { get; set; }

    /// <summary>The same gym on TopLogger, when known.</summary>
    public Guid? ExternalGymId { get; set; }

    /// <summary>On <c>POST</c>: add it although a gym of this name is listed in this town (from contract 1.23.0).</summary>
    public bool? AddAnyway { get; set; }
}
