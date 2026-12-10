// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Apns;

/// <summary>Apple's answer to one send: what it means, the HTTP status (null on a network error) and Apple's reason.</summary>
public sealed record ApnsSendResult(ApnsOutcome Outcome, int? Status, string? Reason);
