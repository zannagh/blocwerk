// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

/// <summary>A refused <c>POST /api/device-link/token</c>, in the OAuth error shape (<c>{"error":"invalid_grant"}</c>).</summary>
/// <param name="Error">The error code.</param>
/// <param name="Message">A sentence for the person, where the code alone does not say what to do.</param>
public sealed record DeviceLinkTokenError(
    string Error,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Message = null);
