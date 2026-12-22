// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>What <see cref="PhotoPlaceEraser"/> can say about a photo.</summary>
public enum PhotoPlaceResult
{
    /// <summary>The photo was read, and names no place and no person.</summary>
    Clean,

    /// <summary>The photo was read, and what could name a place or a person is erased.</summary>
    Erased,

    /// <summary>The photo, or its metadata, cannot be read to the end: it may still name a place or a person and must not leave the server.</summary>
    Unreadable,
}
