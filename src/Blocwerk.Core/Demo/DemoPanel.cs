// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Demo;

/// <summary>A live panel of the source wall as the demo copied it.</summary>
/// <param name="Id">The demo panel.</param>
/// <param name="SourceSha">The hash of the source panel's photo, or null for none.</param>
/// <param name="DemoSha">The hash of the photo the demo stores (cleaned), or null when none came over.</param>
internal sealed record DemoPanel(Guid Id, byte[]? SourceSha, byte[]? DemoSha);
