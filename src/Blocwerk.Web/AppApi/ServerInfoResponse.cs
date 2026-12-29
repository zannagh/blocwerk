// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.AppApi;

/// <summary>The API contract versions this server serves (<c>GET /api/v1/info</c>).</summary>
/// <param name="ContractVersion">The version the server implements.</param>
/// <param name="OldestContractVersion">The oldest version it still serves.</param>
public sealed record ServerInfoResponse(
    [property: OpenApiRequired] string ContractVersion,
    [property: OpenApiRequired] string OldestContractVersion);
