// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Demo;

/// <summary>
/// One decision the app admin saves on the look-over list: a name with its new name (empty to show it as it is), or a
/// photo with what to show (<see cref="DemoPhotoChoice.Keep"/> to show it as it is).
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="Original">The item's <see cref="DemoLookOverItem.Original"/>.</param>
/// <param name="Replacement">For a name: the new name, or null or empty for none.</param>
/// <param name="Photo">For a photo: what to show.</param>
public sealed record DemoLookOverEdit(DemoLookOverKind Kind, string Original, string? Replacement, DemoPhotoChoice Photo);
