// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The sections the app takes the date off.</summary>
/// <param name="SectionIds">The gym's open sections.</param>
public sealed record DeviceSettingSectionsRequest(IReadOnlyList<Guid>? SectionIds);
