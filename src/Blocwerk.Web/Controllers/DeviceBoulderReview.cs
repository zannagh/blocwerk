// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A boulder after its review mark was signed off.</summary>
/// <param name="BoulderId">The boulder.</param>
/// <param name="NeedsReview">Whether it is still marked for review.</param>
public sealed record DeviceBoulderReview(Guid BoulderId, bool NeedsReview);
