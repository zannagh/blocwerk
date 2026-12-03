// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Whether the caller opted in to Apple Health data, and since when.</summary>
public sealed record HealthOptInResponse(bool Enabled, DateTimeOffset? Since);
