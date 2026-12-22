// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>
/// Set while this very page ends its person's sessions and leaves on its own way: <see cref="BrowserSessionCircuitHandler"/>
/// finds its session over too, and a second way out would cancel the first one's page load.
/// </summary>
public sealed class OwnSignOut
{
    /// <summary>Gets or sets a value indicating whether the page is leaving by itself.</summary>
    public bool UnderWay { get; set; }
}
