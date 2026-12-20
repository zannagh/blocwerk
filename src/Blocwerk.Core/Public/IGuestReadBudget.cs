// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// The read budget of the address a public guest's circuit was started from, the same one a static public page takes
/// from. The web host answers it; with none registered a read is not counted.
/// </summary>
public interface IGuestReadBudget
{
    /// <summary>Takes one page read from the address's budget.</summary>
    /// <returns>False when the budget is used up: the read is then refused.</returns>
    bool TryTake();
}
