// <copyright file="WallRefreshApiContracts.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Text.Json.Serialization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>POST …/refresh/{refreshId}/start</c>.</summary>
/// <param name="Choices">
/// Overrides of the sorter's proposal, one per panel (<c>photoId: null</c> keeps that panel's current photo); omitted
/// or empty accepts the proposal as it is, like pressing Start on the sort screen without changing anything.
/// </param>
/// <param name="KeepModel">
/// Panels only: no 3D capture is started and the wall's active 3D model stays as it is, like the page's panels-only
/// start. Defaults to true; send false for the full update with a new 3D model.
/// </param>
/// <param name="FullRevision">
/// The wall was fully reset: nothing is matched or carried over, every detection becomes a new hold and every boulder
/// of the wall is archived when the update is applied. Refused (409) unless every panel gets a new photo. It cannot be
/// undone from the app. Defaults to false.
/// </param>
/// <param name="Quality">The photo-real view's quality for the 3D capture (draft, high, max, ultra); omitted is High.</param>
public sealed record RefreshStartRequest(
    IReadOnlyList<PanelChoice>? Choices = null,
    bool KeepModel = true,
    bool FullRevision = false,
    [property: JsonConverter(typeof(JsonStringEnumConverter<SplatQuality>))] SplatQuality Quality = SplatQuality.High);

/// <summary>Body of <c>POST …/refresh/{refreshId}/apply</c>.</summary>
/// <param name="DecisionsVersion">
/// The <see cref="RefreshSummary.DecisionsVersion"/> of the summary the caller checked (from <c>GET …/summary</c>).
/// Required: Apply promotes only what that summary describes.
/// </param>
public sealed record RefreshApplyRequest(string? DecisionsVersion);

/// <summary>What <c>GET …/refresh/{refreshId}/summary</c> answers: the confirm screen, without applying anything.</summary>
/// <param name="RefreshId">The run.</param>
/// <param name="Status">Where the run is.</param>
/// <param name="CanApply">True when Apply would be taken now: the summary is ready and no 3D check is pending.</param>
/// <param name="DecisionsVersion">The version to send to Apply; null until the summary exists.</param>
/// <param name="Summary">The confirm screen's counts, null until the panel update is prepared.</param>
/// <param name="Picks">The photo proposed (or chosen) per panel.</param>
/// <param name="Steps">The progress timeline.</param>
/// <param name="Error">Why the run stopped, or why the summary was made again.</param>
/// <param name="Check3DPending">True while the update is checked against this visit's new 3D model.</param>
public sealed record RefreshSummaryResponse(
    Guid RefreshId,
    WallRefreshStatus Status,
    bool CanApply,
    string? DecisionsVersion,
    RefreshSummary? Summary,
    IReadOnlyList<PanelPick> Picks,
    IReadOnlyList<RefreshStep> Steps,
    string? Error,
    bool Check3DPending)
{
    /// <summary>The summary of <paramref name="view"/>.</summary>
    public static RefreshSummaryResponse From(WallRefreshView view) => new(
        view.Id,
        view.Status,
        view.Status == WallRefreshStatus.ReadyToApply && !view.Check3DPending,
        view.Summary?.DecisionsVersion,
        view.Summary,
        view.Picks,
        view.Steps,
        view.Error,
        view.Check3DPending);
}

/// <summary>202 of Apply: queued with this version; poll <c>GET …/refresh/{refreshId}</c> until Done (or back at ReadyToApply).</summary>
public sealed record RefreshApplyAccepted(Guid RefreshId, string DecisionsVersion);

/// <summary>409 of Apply: refused (stale version, nothing to apply, a 3D check running); the run's current version.</summary>
public sealed record RefreshApplyRefused(string Error, WallRefreshStatus? Status, string? CurrentDecisionsVersion);

/// <summary>202 of Recheck: whether the check against this visit's 3D model is queued or running (Apply waits for it).</summary>
public sealed record RefreshRecheckResponse(bool Pending);
