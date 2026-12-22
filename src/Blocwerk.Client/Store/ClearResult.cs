// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Client.Store;

/// <summary>What came of "Clear offline data".</summary>
public enum ClearResult
{
    /// <summary>Nobody asked, or one is running.</summary>
    None,

    /// <summary>The device was asked afterwards: nothing is left.</summary>
    Cleared,

    /// <summary>Something is still on the device. Trying again may help.</summary>
    Failed,

    /// <summary>The device's storage is out of this page's reach: only a new page can clear the rest.</summary>
    Reopen,

    /// <summary>No answer within <see cref="ClientStore.ClearLimit"/>. It runs on, and its answer replaces this one.</summary>
    Slow,
}
