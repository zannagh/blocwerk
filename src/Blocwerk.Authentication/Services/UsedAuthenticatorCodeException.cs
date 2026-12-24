// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// The authenticator's code is right, but it was used before. Nothing was changed, and it is no wrong try: it neither
/// counts nor clears the count.
/// </summary>
public sealed class UsedAuthenticatorCodeException() : UserFacingException(Sentence)
{
    /// <summary>What the person reads. A code used by somebody else was probably typed into a fake sign-in page, with the password.</summary>
    public const string Sentence = "This code was already used. Wait for the next one. You didn't use it? Then set a new password.";
}
