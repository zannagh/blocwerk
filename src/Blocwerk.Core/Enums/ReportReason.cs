// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Why a person reports something. Stored as its number; append only.</summary>
public enum ReportReason
{
    /// <summary>Offensive, or harassment.</summary>
    Offensive = 0,

    /// <summary>Sexual content.</summary>
    Sexual = 1,

    /// <summary>Violence or a threat.</summary>
    Violence = 2,

    /// <summary>Spam.</summary>
    Spam = 3,

    /// <summary>Someone's private data.</summary>
    PrivateData = 4,

    /// <summary>Anything else; the note says what.</summary>
    Other = 5,

    /// <summary>Not a reason anyone picks: filed for the app admins when a person blocks another.</summary>
    Blocked = 6,
}
