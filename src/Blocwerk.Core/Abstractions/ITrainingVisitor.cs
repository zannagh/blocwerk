// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Abstractions;

/// <summary>
/// The browser of somebody without an account, as Wall Training sees it. Nothing else reads its cookie.
/// </summary>
public interface ITrainingVisitor
{
    /// <summary>Nobody is signed in and the call comes from one of Wall Training's own browser routes.</summary>
    bool IsGuest { get; }

    /// <summary>The secret of this browser's cookie; null before the first upload.</summary>
    string? Secret { get; }

    /// <summary>The version of the notice this request says was accepted, with the first upload.</summary>
    int? AcceptedNotice { get; }

    /// <summary>Gives the browser the cookie with <paramref name="secret"/>.</summary>
    void Remember(string secret);

    /// <summary>
    /// For a signed-in person: the guest secret this browser holds and they have not called "not mine", or null. It gives
    /// no access to the photos, only the question whether to move them.
    /// </summary>
    string? UnclaimedSecret { get; }
}
