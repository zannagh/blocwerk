// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Abstractions;

/// <summary>Two-factor is on already: a new authenticator needs the old one switched off first, with a code.</summary>
public sealed class TotpAlreadyOnException()
    : UserFacingException("Two-factor is already on for this account. To set up another authenticator, switch it off first with a code from the current one.");
