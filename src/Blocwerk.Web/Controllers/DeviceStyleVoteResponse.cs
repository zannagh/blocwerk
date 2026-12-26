// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A boulder's styles after the caller voted, and the caller's own vote.</summary>
/// <param name="Tags">What the boulder is like now; null after taking back where the caller does not read it.</param>
/// <param name="Mine">The caller's vote, or null when they took it all back.</param>
public sealed record DeviceStyleVoteResponse(DeviceSectionTags? Tags, DeviceStyleChoice? Mine);
