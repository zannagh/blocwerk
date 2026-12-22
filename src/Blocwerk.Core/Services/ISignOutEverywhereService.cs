// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>Ends every browser session of the signed-in person.</summary>
public interface ISignOutEverywhereService
{
    /// <summary>
    /// Ends every browser session of the signed-in person, this one included, and stops the notifications of all their
    /// browsers. Linked apps and API keys keep working.
    /// </summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>When stored.</returns>
    /// <exception cref="UnauthorizedAccessException">Nobody is signed in.</exception>
    /// <exception cref="Abstractions.KioskRestrictedException">Asked on a kiosk.</exception>
    /// <exception cref="Abstractions.ApiKeySessionRestrictedException">Asked by a session signed in with an API key.</exception>
    Task EndAllAsync(CancellationToken ct = default);
}
