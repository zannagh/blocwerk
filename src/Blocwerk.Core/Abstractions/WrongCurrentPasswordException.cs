// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Abstractions;

/// <summary>The current password, asked for before a new one is stored, was missing or wrong.</summary>
public sealed class WrongCurrentPasswordException() : UserFacingException("Your current password is incorrect.");
