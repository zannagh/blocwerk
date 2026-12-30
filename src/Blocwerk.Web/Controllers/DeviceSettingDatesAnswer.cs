// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>What setting dates left to do.</summary>
/// <param name="NeedsNewDay">Other sections whose date a new time zone would have put in the past; it was taken off.</param>
public sealed record DeviceSettingDatesAnswer(IReadOnlyList<Guid> NeedsNewDay);
