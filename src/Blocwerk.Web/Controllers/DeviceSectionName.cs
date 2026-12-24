// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A section of a gym by id and name: a closed one, or the one just added.</summary>
/// <param name="Id">The section.</param>
/// <param name="Name">Its name.</param>
public sealed record DeviceSectionName(Guid Id, string Name);
