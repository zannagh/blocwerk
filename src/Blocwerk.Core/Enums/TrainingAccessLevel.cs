// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Who Wall Training is open to. Somebody an administrator switched off stays off at every level.</summary>
public enum TrainingAccessLevel
{
    /// <summary>Everybody, also a visitor without an account.</summary>
    Everybody = 0,

    /// <summary>Every signed-in person.</summary>
    SignedIn = 1,

    /// <summary>Only the people an administrator switched on.</summary>
    Named = 2,
}
