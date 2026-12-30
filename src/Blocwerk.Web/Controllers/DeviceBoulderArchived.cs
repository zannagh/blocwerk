// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A boulder after it was archived or restored.</summary>
/// <param name="BoulderId">The boulder.</param>
/// <param name="IsArchived">True when it is in the archive.</param>
public sealed record DeviceBoulderArchived(Guid BoulderId, bool IsArchived);
