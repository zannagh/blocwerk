// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A report as its reporter gets it back.</summary>
/// <param name="Id">The report.</param>
/// <param name="Status">Where it stands, by name.</param>
public sealed record DeviceFiledReport(Guid Id, string Status);
