// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.Apns;

/// <summary>One resolved recipient device, before the payload is attached. Kept apart so resolution is testable alone.</summary>
internal sealed record ApnsSendTarget(Guid DeviceId, string Token, ApnsEnvironment Environment, string? InstanceUrl);
