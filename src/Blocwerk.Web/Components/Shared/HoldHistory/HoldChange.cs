// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared.HoldHistory;

/// <summary>
/// One hold in a step: its fields before and after, null where it did not exist. <paramref name="Instance"/> is the object
/// the editor works with, put back for a deleted or added hold at <paramref name="Index"/>.
/// </summary>
internal sealed record HoldChange(Hold Instance, Hold? Before, Hold? After, int Index);
