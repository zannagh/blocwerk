// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using Blocwerk.Core.OwnRunners;

namespace Blocwerk.Core.Tests;

/// <summary>In the tests a guarded photo read without a wall in scope is an error, not a log line.</summary>
internal static class RefuseUnscopedPhotoReads
{
    [ModuleInitializer]
    internal static void Set() => OwnRunnersOnlyGate.RefuseUnscoped = true;
}
