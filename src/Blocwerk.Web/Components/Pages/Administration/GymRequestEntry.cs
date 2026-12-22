// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>A waiting request with what the app admin typed for it.</summary>
/// <param name="request">The request.</param>
/// <param name="similar">The gyms with a similar name there are.</param>
public sealed class GymRequestEntry(GymRequestView request, IReadOnlyList<GymView> similar)
{
    /// <summary>Gets or sets the request as last read; what is typed below stays.</summary>
    public GymRequestView Request { get; set; } = request;

    public IReadOnlyList<GymView> Similar { get; } = similar;

    /// <summary>Gets or sets the name the gym gets.</summary>
    public string Name { get; set; } = request.Name;

    /// <summary>Gets or sets the address the gym gets.</summary>
    public string Address { get; set; } = request.Address;

    /// <summary>Gets or sets why it is declined.</summary>
    public string Reason { get; set; } = string.Empty;
}
