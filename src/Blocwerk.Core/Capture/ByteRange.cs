// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture;

/// <summary>A range of a file's bytes.</summary>
/// <param name="Start">Its first byte.</param>
/// <param name="End">The first byte after it.</param>
internal readonly record struct ByteRange(int Start, int End)
{
    public int Length => End - Start;

    public bool Overlaps(ByteRange other) => Start < other.End && other.Start < End;
}
