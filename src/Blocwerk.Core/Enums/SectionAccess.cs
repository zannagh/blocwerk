// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What a context may do in the one gym section it was opened for. Each level includes the ones before.</summary>
public enum SectionAccess
{
    /// <summary>Reads the section; every save into it is refused.</summary>
    Read = 0,

    /// <summary>Adds and changes what stands in the section: boulders, comments, logs. Never the section itself.</summary>
    TakePart = 1,

    /// <summary>Also adds, renames and archives the section itself.</summary>
    Manage = 2,
}
