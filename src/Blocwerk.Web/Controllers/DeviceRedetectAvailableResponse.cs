// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Whether the hold editor offers re-detect.</summary>
/// <param name="Available">Whether re-detect is switched on for this installation.</param>
public sealed record DeviceRedetectAvailableResponse(bool Available);
