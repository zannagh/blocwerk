// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Holds;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What the options of the selected hold change: name, type, material, colour, size and outline.</summary>
public partial class WallPhotoEditor
{
    private void ApplyName()
    {
        if (_namingHoldId == null) return;
        var hold = Holds.FirstOrDefault(h => h.Id == _namingHoldId);
        if (hold == null) return;
        SetHoldName(hold, _nameInput);
        _namingHoldId = null;
    }

    private void SetHoldName(Hold hold, string? name)
    {
        TakeSnapshot();
        hold.Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        handChoices.Note(hold, nameof(Hold.Name));
        _updatedHoldIds.Add(hold.Id);
    }

    private bool CanResetToCircle => CanEdit && !InitialShapeEditHoldId.HasValue
        && OnBatchSave.HasDelegate;

    private void ResetShapeToCircle(Hold hold)
    {
        TakeSnapshot();
        if (!HoldGeometryEdits.ResetToCircle(hold))
        {
            return;
        }

        circleResetIds.Add(hold.Id);
        TrackUpdate(hold);
    }

    private Task DeleteSelected() => _selectedHoldId is { } id ? RequestDeleteAsync(id) : Task.CompletedTask;

    private void OnRadiusChange(ChangeEventArgs e)
    {
        if (_selectedHoldId == null || !int.TryParse(e.Value?.ToString(), out var val)) return;
        _selectedRadius = val / 1000.0;
        var hold = Holds.FirstOrDefault(h => h.Id == _selectedHoldId);
        if (hold == null) return;
        TakeSnapshot(slider: true);
        hold.Radius = _selectedRadius;
        if (hold.ShapePoints != null) hold.ShapePoints = ShapePoint.DefaultOctagon(_selectedRadius);
        handChoices.Note(hold, nameof(Hold.Radius));
        DropPocketHoles(hold);
        _updatedHoldIds.Add(hold.Id);
    }

    /// <summary>
    /// Client-side mirror of the server rule in <see cref="Hold.IsReshape"/>: a manual outer-shape edit
    /// drops the detected pocket holes (they were measured against the detected outline),
    /// so the preview matches what the save persists. Undo restores them via <see cref="TakeSnapshot"/>.
    /// </summary>
    private static void DropPocketHoles(Hold hold) => hold.ShapeHoles = null;

    private void SetSelectedCategory(HoldCategory cat)
    {
        var h = Holds.FirstOrDefault(h => h.Id == _selectedHoldId);
        if (h == null) return;
        TakeSnapshot();
        h.Category = cat;
        handChoices.Note(h, nameof(Hold.Category));
        _updatedHoldIds.Add(h.Id);
    }

    private void ToggleKickboard(Hold h)
    {
        TakeSnapshot();
        h.IsOnKickboard = !h.IsOnKickboard;
        handChoices.Note(h, nameof(Hold.IsOnKickboard));
        _updatedHoldIds.Add(h.Id);
    }

    private void OnSelectedColorChange(Hold h, ChangeEventArgs e)
    {
        if (h.Id != _selectedHoldId)
        {
            return;     // the walk went on meanwhile: the next hold has not been seen yet
        }

        TakeSnapshot();
        var v = e.Value?.ToString();
        h.Color = v == "none" ? null : v;
        h.ProposedColor = null;
        handChoices.Note(h, nameof(Hold.Color));
        _updatedHoldIds.Add(h.Id);
    }

    // The detection's colour is right: the hold keeps it and stops being marked as suggested.
    private void ConfirmProposedColor(Hold h)
    {
        if (!h.HasProposedColor)
        {
            return;     // a second press before the walk went on
        }

        TakeSnapshot();
        h.ProposedColor = null;
        _updatedHoldIds.Add(h.Id);
    }

    private void OnAddMaterialChange(ChangeEventArgs e)
    {
        if (!Enum.TryParse<HoldMaterial>(e.Value?.ToString(), out var m)) return;
        _addMaterial = m;
        // Keep the pending color legal for the new material (e.g. drop blue when
        // switching to wood, defaulting wood to its medium tone).
        _addColor = HoldPalette.CoerceTo(_addColor == "none" ? null : _addColor, m)
            ?? (m == HoldMaterial.Wood ? "wood-medium" : "none");
    }

    private void OnAddColorChange(ChangeEventArgs e)
    {
        _addColor = e.Value?.ToString() ?? "none";
    }

    private void OnSelectedMaterialChange(Hold h, ChangeEventArgs e)
    {
        TakeSnapshot();
        h.Material = Enum.TryParse<HoldMaterial>(e.Value?.ToString(), out var m) ? m : null;
        // A blue hold turned wooden can't stay blue; snap it to a valid tone.
        h.Color = HoldPalette.CoerceTo(h.Color, h.Material)
            ?? (h.Material == HoldMaterial.Wood ? "wood-medium" : null);
        handChoices.Note(h, nameof(Hold.Material));
        _updatedHoldIds.Add(h.Id);
    }

    private void OnSelectedHandTypeChange(Hold h, ChangeEventArgs e)
    {
        TakeSnapshot();
        h.HandType = Enum.TryParse<HoldHandType>(e.Value?.ToString(), out var t) ? t : null;
        handChoices.Note(h, nameof(Hold.HandType));
        _updatedHoldIds.Add(h.Id);
    }

    // Painting a wood tone implies the hold is wooden, and vice versa — keep the
    // material in step so its color stays selectable in the dropdown.
    private static void SyncMaterialToColor(Hold hold)
    {
        if (HoldPalette.WoodColors.Any(c => c.Key == hold.Color))
        {
            hold.Material = HoldMaterial.Wood;
        }
        else if (hold.Material == HoldMaterial.Wood)
        {
            hold.Material = null;
        }
    }
}
