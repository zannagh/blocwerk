// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web;

/// <summary>
/// The version of the API that API-key clients call, apart from the server's release number. A change to the
/// described API raises it: minor when it only adds, major otherwise (blocwerk-contracts, <c>docs/versioning.md</c>).
/// </summary>
public static class AppApiContract
{
    /// <summary>The version this server implements, written to the OpenAPI document's <c>info.version</c>.</summary>
    public const string Version = "1.1.0";
}
