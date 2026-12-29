// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web;

/// <summary>
/// Puts a route outside the API-key surface into the OpenAPI document: the companion app calls it too (signing in,
/// reading without an account, media), so it is part of what an app in the field expects.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class OpenApiAppRouteAttribute : Attribute;
