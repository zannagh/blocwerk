// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>
/// A person's own answer to what others see of them, once for the visitors of public walls and once for gyms. Not stored as
/// such: it is read from the account's switches (<see cref="Public.OwnSharingAnswer"/>).
/// </summary>
public enum ShownAs
{
    /// <summary>Nothing they did, under no name.</summary>
    Nothing,

    /// <summary>What they did, under a made-up name.</summary>
    MadeUp,

    /// <summary>As themselves.</summary>
    Name,
}
