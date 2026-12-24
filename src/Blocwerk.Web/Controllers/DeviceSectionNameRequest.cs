// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The name of a section the companion app adds or renames.</summary>
/// <param name="Name">The name.</param>
public sealed record DeviceSectionNameRequest(string? Name);
