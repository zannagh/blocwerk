// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Apple;

/// <summary>What <see cref="AppleConfirmCookie"/> sealed: a web Sign in with Apple waiting for its owner's decision.</summary>
/// <param name="UserId">The account the Apple ID is linked to.</param>
/// <param name="Subject">The Apple ID (<c>sub</c>) that signed in.</param>
/// <param name="SignedIn">
/// True once a password, TOTP or provider sign-in to that same account followed in this browser; only then may the
/// owner confirm or remove the link.
/// </param>
public sealed record AppleConfirmPending(Guid UserId, string Subject, bool SignedIn);
