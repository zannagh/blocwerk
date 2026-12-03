// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>How good a session was, 1 to 5.</summary>
public static class SessionRatingScale
{
    public const int Min = 1;

    public const int Max = 5;

    public static bool IsValid(int rating) => rating is >= Min and <= Max;
}
