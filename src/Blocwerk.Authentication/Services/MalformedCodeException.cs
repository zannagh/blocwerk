// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;

namespace Blocwerk.Authentication.Services;

/// <summary>What was typed is neither an authenticator's code nor a recovery code. It can never be right, so it is no wrong try.</summary>
public sealed class MalformedCodeException() : UserFacingException(Sentence)
{
    /// <summary>What the person reads.</summary>
    public const string Sentence = "The code from your authenticator app has 6 digits. " + RecoveryCodeFormat.Sentence;
}
