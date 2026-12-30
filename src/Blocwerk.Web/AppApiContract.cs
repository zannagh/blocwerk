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
    public const string Version = "1.20.0";

    /// <summary>
    /// The oldest version this server still serves: a client built against it, or anything newer up to
    /// <see cref="Version"/>, works. CI compares the description with every published snapshot from here on
    /// (<c>build/check-api-contract.sh</c>), so raising it is the one way to make a breaking change.
    /// </summary>
    public const string OldestServed = "1.0.0";
}
