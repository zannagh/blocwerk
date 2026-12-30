// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The gym's usual finishing time.</summary>
/// <param name="FinishBy">The time; null for the default.</param>
public sealed record DeviceSettingFinishRequest(TimeOnly? FinishBy);
