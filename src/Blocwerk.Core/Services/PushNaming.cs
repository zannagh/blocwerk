// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>How a push speaks of whoever it is about.</summary>
internal enum PushNaming
{
    /// <summary>By name, and not to who blocked them: on every wall, and in a gym's section for who shares their info.</summary>
    Named,

    /// <summary>As "Someone", past blocks. No made-up name, which holds for one reader's visit alone.</summary>
    Unnamed,

    /// <summary>No push: a section shows nothing of who stopped sharing or picked "nothing", and no clip of who does not share.</summary>
    Silent,
}
