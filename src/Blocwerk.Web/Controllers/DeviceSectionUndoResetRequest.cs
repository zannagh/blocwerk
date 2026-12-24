// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Which reset of a section the companion app undoes.</summary>
/// <param name="At">When it was, exactly as the section's <c>lastReset.at</c> answered it.</param>
public sealed record DeviceSectionUndoResetRequest(DateTimeOffset? At);
