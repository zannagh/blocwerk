// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>A boulder a tablet may not create with nobody signed in; the message is a sentence for the person at it.</summary>
public sealed class KioskSettingRefusedException(string message) : UnauthorizedAccessException(message);
