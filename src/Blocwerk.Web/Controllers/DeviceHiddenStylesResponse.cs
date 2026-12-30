// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A boulder's styles after the gym changed what of them it shows.</summary>
/// <param name="Tags">What the boulder is like now, without the hidden ones; null when it is gone meanwhile.</param>
/// <param name="Hidden">All that is hidden now; null when the boulder is gone meanwhile.</param>
public sealed record DeviceHiddenStylesResponse(DeviceSectionTags? Tags, DeviceStyleChoice? Hidden);
