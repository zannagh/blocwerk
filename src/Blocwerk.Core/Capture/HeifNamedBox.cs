// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture;

/// <summary>A box of a HEIC file with its type.</summary>
/// <param name="Type">The four letters.</param>
/// <param name="Start">Where its header starts; the type is 4 bytes behind that.</param>
/// <param name="Payload">Where its content starts.</param>
/// <param name="End">Where it ends.</param>
internal readonly record struct HeifNamedBox(string Type, int Start, int Payload, int End);
