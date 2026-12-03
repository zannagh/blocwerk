// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A 409 for Health times: <c>reason</c> is notEnabled, typed, stale or overlap.</summary>
public sealed record HealthRefusalResponse(string Message, string Reason);
