// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Abstractions;

/// <summary>The caller named a gym they may not see, or none (as their home).</summary>
public sealed class GymNotVisibleException : InvalidOperationException
{
    public GymNotVisibleException(string message)
        : base(message)
    {
    }
}
