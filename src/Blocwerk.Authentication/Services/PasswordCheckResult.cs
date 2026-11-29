// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Authentication.Services;

/// <summary>The password step's verdict and, unless it failed, the account it proved.</summary>
/// <param name="Outcome">The verdict.</param>
/// <param name="User">The account, set for <see cref="PasswordCheckOutcome.Passed"/> and <see cref="PasswordCheckOutcome.TotpRequired"/>.</param>
public sealed record PasswordCheckResult(PasswordCheckOutcome Outcome, User? User = null);
