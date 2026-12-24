// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>How others see somebody in a gym's sections: what the page tells them before they write there.</summary>
public enum SectionNaming
{
    /// <summary>They never shared their info in gyms: a made-up name stands with their comments, and nobody else is shown their videos.</summary>
    MadeUp,

    /// <summary>They share their info: their name stands with their comments and videos.</summary>
    Named,

    /// <summary>They shared it once and do not any more, or their account is hidden: others see nothing of what they write.</summary>
    LeftOut,
}
