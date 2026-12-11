// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Apns;

/// <summary>What Apple's answer to one send means for the sender.</summary>
public enum ApnsOutcome
{
    /// <summary>200: accepted.</summary>
    Delivered,

    /// <summary>410 Unregistered, or 400 BadDeviceToken / DeviceTokenNotForTopic: the token is dead; delete it.</summary>
    Unregistered,

    /// <summary>403 ExpiredProviderToken: make a new provider token and try once more.</summary>
    ProviderTokenExpired,

    /// <summary>429, 500, 503, a timeout or a network error: worth another try later.</summary>
    Retry,

    /// <summary>Anything else (a bad request, a refused key): logged and dropped.</summary>
    Dropped,
}
