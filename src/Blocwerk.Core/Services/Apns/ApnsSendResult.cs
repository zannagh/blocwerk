// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Apns;

/// <summary>
/// Apple's answer to one send: what it means, the HTTP status (null on a network error), Apple's reason, and the provider
/// token the request carried (null when none was sent).
/// </summary>
public sealed record ApnsSendResult(ApnsOutcome Outcome, int? Status, string? Reason, string? ProviderToken = null);
