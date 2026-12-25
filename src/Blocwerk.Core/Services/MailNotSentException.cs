// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// A mail could not be sent. The message names the kind of failure only, and there is no inner exception, so it can be
/// logged as it is.
/// </summary>
/// <param name="failure">The kind of failure.</param>
public sealed class MailNotSentException(string failure) : Exception(failure);
