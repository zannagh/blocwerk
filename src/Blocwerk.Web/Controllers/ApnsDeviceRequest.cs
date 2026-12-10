// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// <c>PUT /api/v1/me/devices/apns</c>: the app's device token (hex), which gateway it belongs to (<c>production</c>,
/// the default, or <c>sandbox</c> for builds run from Xcode) and the instance address as the app knows it (optional;
/// echoed in every push so a tap opens the right instance).
/// </summary>
public sealed record ApnsDeviceRequest(
    [property: JsonPropertyName("token")] string? Token,
    [property: JsonPropertyName("environment")] string? Environment,
    [property: JsonPropertyName("instanceUrl")] string? InstanceUrl);
