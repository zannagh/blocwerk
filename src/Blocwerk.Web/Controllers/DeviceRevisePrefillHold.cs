// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>One pre-selected hold of the revise page.</summary>
/// <param name="HoldId">A hold of today's wall.</param>
/// <param name="Type">Its role on the boulder: Normal, Start, Top, …</param>
/// <param name="Usage">HandAndFoot, HandOnly or FootOnly.</param>
/// <param name="Guessed">True when the pick is only a guess (position fallback) or its lineage says the hold changed: the
/// web marks these for the setter to confirm before saving.</param>
public sealed record DeviceRevisePrefillHold(Guid HoldId, string Type, string Usage, bool Guessed);
