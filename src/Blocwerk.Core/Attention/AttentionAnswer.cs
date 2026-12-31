// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Attention;

/// <summary>An answer that can be given to an entry without opening its page.</summary>
public enum AttentionAnswer
{
    Approve,
    ApproveAsGuest,
    Decline,
    DeclineAndBlock,
    MoveGrade,
    KeepGrade,
    LooksFine,
    Hide,
}
