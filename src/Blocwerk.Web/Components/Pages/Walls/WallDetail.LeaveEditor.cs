// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>Unsaved hold changes are not dropped without a question, whichever way edit mode is left.</summary>
public partial class WallDetail
{
    private UnsavedHoldsGuard? unsavedHolds;

    private Task OnUnsavedHolds(bool unsaved) => unsavedHolds?.SetUnsavedAsync(unsaved) ?? Task.CompletedTask;

    private Task<bool> MayLeaveEditorAsync() => unsavedHolds?.MayLeaveAsync() ?? Task.FromResult(true);
}
