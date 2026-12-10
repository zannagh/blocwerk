// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.Apns;

/// <summary>One queued push to one device: the stored row (pruned when Apple says the token is dead) and the ready JSON.</summary>
public sealed record ApnsSendJob(
    Guid DeviceId,
    string Token,
    ApnsEnvironment Environment,
    string PayloadJson,
    string CollapseId);
