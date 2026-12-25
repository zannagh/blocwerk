// <copyright file="BoulderRevise.DeployFlush.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The pre-deploy flush of an unsaved revise (see <see cref="CircuitEditFlush"/>). There is no "draft revision" of a
/// live or historic boulder: <c>ReviseBoulderAsync</c> rewrites it in place and, for a historic one, brings it back
/// live, so saving half a revise would publish it. Only a DRAFT boulder is saved on the server (its revise keeps it a
/// draft). Everything else is kept on the device and restored into this page after the reload.
/// </summary>
public partial class BoulderRevise
{
    private IDisposable? _flushRegistration;
    private Guid? _flushUserId;
    private string? _pristineSnapshot;
    private bool _restoreChecked;

    // The form has loaded and taken back a kept copy: only now may what was entered before that go in, or it would be
    // overwritten, or count as "nothing to save". Saving waits for it too: the fields already show it.
    private bool _formReady;

    [Inject]
    private CircuitEditFlush EditFlush { get; set; } = default!;

    [Inject]
    private Blocwerk.Core.Abstractions.IKioskContext KioskContext { get; set; } = default!;

    private string KeepKey => KeptCopyKey.For(_flushUserId, KioskContext, $"boulder-revise:{BoulderId}");

    private string ReviseUrl => $"/walls/{WallId}/boulders/{BoulderId}/revise";

    // The form is drawn only from here on: an earlier drawing would show the boulder half read (see BoulderCreate).
    private bool FormFilled => _pristineSnapshot is not null;

    private bool IsDirty => _pristineSnapshot is not null && SnapshotJson != _pristineSnapshot;

    // The form with the boulder as it was when this edit began (see BaseKeep).
    private string? KeepPayload => IsDirty ? new BaseKeep(SnapshotJson, _pristineSnapshot!).ToJson() : null;

    /// <summary>Called once a boulder this user may revise has loaded: what it looks like now is "nothing to save".</summary>
    private void ArmDeployFlush()
    {
        _pristineSnapshot = SnapshotJson;
        _restoreChecked = false;
        _flushRegistration ??= EditFlush.Register(
            InvokeAsync, FlushForDeployAsync, () => new EditFlushTarget("boulder revise", WallId, _flushUserId),
            () => _editLease);
    }

    /// <summary>
    /// The save went through: what it sent is no unsaved edit any more. Drawn at once, because the page may be left or
    /// the phone locked before the boulder's page is there, and what the form still offers then is kept.
    /// </summary>
    private void NothingUnsavedAfter(string submitted)
    {
        _pristineSnapshot = submitted;
        StateHasChanged();
    }

    private void DisarmDeployFlush()
    {
        _pristineSnapshot = null;
        _restoreChecked = true;
        _formReady = false;
    }

    private async Task<EditFlushOutcome> FlushForDeployAsync()
    {
        var action = _boulder is null
            ? EditFlushAction.Nothing
            : EditorFlushPolicy.BoulderRevise(IsDirty, _isSubmitting, _boulder.IsDraft);
        if (action == EditFlushAction.Nothing)
        {
            return EditFlushOutcome.NothingToSave;
        }

        if (action == EditFlushAction.SaveOnServer && await TrySaveDraftAsync())
        {
            return EditFlushOutcome.SavedOnServer;
        }

        var notice = $"Your changes to “{_name}” were kept on this device before an update; they are back in Revise.";
        return KeepPayload is { } payload && await DeployDraftInterop.KeepAsync(JS, KeepKey, payload, notice, ReviseUrl)
            ? EditFlushOutcome.KeptOnDevice
            : EditFlushOutcome.NotSaved;
    }

    private async Task<bool> TrySaveDraftAsync()
    {
        try
        {
            _isSubmitting = true;
            var saved = await BoulderService.ReviseBoulderAsync(
                BoulderId, ReplaceHolds ? _selectedHolds : null, _name, _grade ?? string.Empty, _allKickboardOn, EffectiveHandsFollowFeet,
                _footColorOnly ?? string.Empty, _noMatch, _selectedSetters.ToList(), _customRule ?? string.Empty, _styles,
                new BoulderHoldTypeChange(_holdTypes, KnownHoldTypes), SavedLapGrades, filledInEarlier: true);

            // Saved. Everything below needs the browser, is bounded, and cannot undo the save.
            await DeployDraftInterop.TellSavedAsync(JS, KeepKey, $"Your draft “{_name}” was saved before an update. {Blocwerk.Core.Services.BoulderService.LoweredNote(saved, _grade, SavedLapGrades)}".TrimEnd(), DetailUrl);
            try
            {
                Navigation.NavigateTo(DetailUrl);
            }
            catch (Exception ex) when (ex is InvalidOperationException or NavigationException)
            {
                // The browser is unreachable; the saved draft is what this page reloads with.
            }

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _isSubmitting = false;
            Logger.LogWarning(ex, "Pre-deploy save of draft {BoulderId} failed; keeping it on the device", BoulderId);
            return false;
        }
    }

    // What is kept can be what was saved: the page was left before it heard that the save went through.
    private static bool IsAsStored(Boulder boulder, BoulderFormSnapshot kept, BoulderHoldTypeChange? holdTypes) => Blocwerk.Core.Services.BoulderService.IsAsStored(
        boulder,
        kept.Holds?.Select(h => h.ToInput()).ToList(),
        kept.Name,
        kept.Grade,
        kept.KickboardFootholdsOn,
        kept.HandsFollowFeet,
        kept.FootColorOnly,
        kept.NoMatch,
        kept.Setters,
        kept.CustomRule,
        (BoulderStyle?)kept.Styles,
        holdTypes,
        kept.LapGrades);

    /// <summary>Takes back a revise kept on this device for this boulder, once per loaded route.</summary>
    private async Task RestoreKeptAsync()
    {
        _restoreChecked = true;
        // Read before the wait: another boulder's route may open meanwhile.
        var boulder = _boulder;
        var copy = await DeployDraftInterop.TakeAsync(JS, KeepKey, quiet: true);
        var kept = BaseKeep.TryParse(copy?.Payload);
        var snapshot = BoulderFormSnapshot.TryParse(kept?.State);
        if (boulder is null || kept is null || snapshot is null || snapshot.Id != BoulderId)
        {
            return;
        }

        // A 0.7.0 page kept one holdType; it speaks for the grips only (BoulderHoldTypeChange.FromLegacy).
        var holdTypes = BoulderHoldTypeChange.FromRequest(
            snapshot.HoldTypes, snapshot.HoldType, _holdTypeCatalog, (BoulderHoldType?)snapshot.KnownHoldTypes);
        if (IsAsStored(boulder, snapshot, holdTypes))
        {
            return;
        }

        var changedSince = kept.Base != _pristineSnapshot;
        if (copy is { FromDeploy: false })
        {
            await DeployDraftInterop.SayRestoredAsync(JS, KeepKey, changedSince ? BaseKeep.RestoredOverChange : null);
        }
        else if (changedSince)
        {
            await DeployDraftInterop.ShowAsync(JS, BaseKeep.ChangedSince, ReviseUrl);
        }

        var displayIds = _displayHolds.Select(h => h.Id).ToHashSet();
        _name = string.IsNullOrWhiteSpace(snapshot.Name) ? _name : snapshot.Name;
        _grade = snapshot.Grade;
        _lapGrades = snapshot.LapGrades ?? _lapGrades;
        _allKickboardOn = snapshot.KickboardFootholdsOn;
        _handsFollowFeet = snapshot.HandsFollowFeet;
        _footColorOnly = string.IsNullOrEmpty(snapshot.FootColorOnly) ? null : snapshot.FootColorOnly;
        _noMatch = snapshot.NoMatch;
        _customRule = snapshot.CustomRule;
        if (snapshot.Holds is not null)
        {
            _selectedHolds = snapshot.Holds.Where(h => displayIds.Contains(h.HoldId)).Select(h => h.ToInput()).ToList();
        }

        _styles = snapshot.Styles is { } keptStyles ? BoulderStyles.Normalize((BoulderStyle)keptStyles) : _styles;
        _holdTypes = holdTypes?.ApplyTo(_holdTypes) ?? _holdTypes;
        _selectedSetters.Clear();
        foreach (var id in (snapshot.Setters ?? []).Where(id => _members.Any(m => m.UserId == id)))
        {
            _selectedSetters.Add(id);
        }

        StateHasChanged();
    }

    private void DisposeDeployFlush()
    {
        _flushRegistration?.Dispose();
        if (!EditFlush.Stopping)
        {
            _ = DeployDraftInterop.DropAsync(JS, KeepKey);
        }
    }
}
