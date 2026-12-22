// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>A range of a photo that is to be overwritten.</summary>
/// <param name="Range">Where.</param>
/// <param name="Fill">The byte written there.</param>
internal readonly record struct PhotoWrite(ByteRange Range, byte Fill);
