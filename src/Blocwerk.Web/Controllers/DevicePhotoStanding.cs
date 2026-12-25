// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The wall page's line about the hold search of the first photo.</summary>
/// <param name="Text">The page's sentence.</param>
/// <param name="Busy">The search is under way.</param>
/// <param name="Alert">The search failed.</param>
/// <param name="CanRetry">The caller may start the search again.</param>
public sealed record DevicePhotoStanding(string Text, bool Busy, bool Alert, bool CanRetry);
