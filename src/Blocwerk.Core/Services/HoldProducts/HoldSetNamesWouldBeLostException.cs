// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A change that would leave holds without their set name, not confirmed for that many: nothing was written.</summary>
public sealed class HoldSetNamesWouldBeLostException(int holds)
    : UserFacingException($"{holds} {(holds == 1 ? "hold" : "holds")} would lose the name from the set. Check again and confirm.")
{
    /// <summary>How many holds would lose it.</summary>
    public int Holds { get; } = holds;
}
