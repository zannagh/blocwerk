// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests;

/// <summary>The panel viewer with a short opening wait, so a stalled read is tested without waiting seconds.</summary>
public class QuickOpeningViewer : MultiPanelViewer
{
    internal override TimeSpan OpeningWait => TimeSpan.FromMilliseconds(50);
}
