// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.OwnRunners;

/// <summary>Puts back the scope that was open before.</summary>
internal sealed class ServerReadScopeHandle(Guid? previous) : IDisposable
{
    public void Dispose() => ServerReadScope.Restore(previous);
}
