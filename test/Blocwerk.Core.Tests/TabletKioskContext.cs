// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A session on a wall's tablet.</summary>
internal sealed class TabletKioskContext(Guid? wallId = null) : IKioskContext
{
    public bool IsKiosk => true;

    public Guid? KioskWallId => wallId;

    public Guid? KioskApiKeyId => null;

    public Guid? VisitorWallId => null;

    public DateTimeOffset? VisitorExpiresAt => null;

    public Task InitializeAsync() => Task.CompletedTask;
}
