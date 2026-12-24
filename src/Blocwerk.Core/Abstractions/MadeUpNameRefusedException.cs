// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Abstractions;

/// <summary>
/// The caller asked for a made-up name in a place where their real one was shown before: whoever read it there would know
/// whose the made-up name is.
/// </summary>
public sealed class MadeUpNameRefusedException : InvalidOperationException
{
    public MadeUpNameRefusedException()
        : base("Your name was shown there before, so a made-up name would not hide who you are.")
    {
    }
}
