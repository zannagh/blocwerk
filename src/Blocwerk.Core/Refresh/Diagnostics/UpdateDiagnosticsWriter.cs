// <copyright file="UpdateDiagnosticsWriter.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Text.Json;
using System.Text.Json.Serialization;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>
/// Completes a run's <see cref="UpdateDiagnostics"/> with the quick review's decision per old hold and its reason, writes
/// it as <c>update-diagnostics/{run}.json</c> (the latest matching of the run wins) and logs a summary. Never fails the
/// update: a file that cannot be written is logged.
/// </summary>
internal static class UpdateDiagnosticsWriter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    /// <summary>Writes the run's diagnostics, when there are any.</summary>
    /// <param name="settings">The switch and folder.</param>
    /// <param name="refreshId">The run.</param>
    /// <param name="diagnostics">What the matching weighed, or null (diagnostics off).</param>
    /// <param name="decisions">The quick review's decisions.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The completed diagnostics, or null when nothing was written.</returns>
    public static async Task<UpdateDiagnostics?> WriteAsync(
        UpdateDiagnosticsSettings? settings, Guid refreshId, UpdateDiagnostics? diagnostics, IReadOnlyList<CarryoverDecision> decisions, ILogger logger, CancellationToken ct)
    {
        if (settings is not { Enabled: true } || diagnostics is null)
        {
            return null;
        }

        var path = settings.FileOf(refreshId);
        try
        {
            var done = Complete(diagnostics, decisions) with { RefreshId = refreshId, WrittenAt = DateTimeOffset.UtcNow };
            Directory.CreateDirectory(settings.Folder);
            var temp = path + ".tmp";
            await File.WriteAllBytesAsync(temp, JsonSerializer.SerializeToUtf8Bytes(done, Json), ct);
            File.Move(temp, path, overwrite: true);
            LogSummary(logger, refreshId, done, path);
            return done;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Diagnostics never fail an update.
            logger.LogWarning(ex, "Update diagnostics of run {RefreshId} could not be written to {Path}", refreshId, path);
            return null;
        }
    }

    /// <summary>Adds each old hold's decision and its reason.</summary>
    /// <param name="diagnostics">What the matching weighed.</param>
    /// <param name="decisions">The quick review's decisions.</param>
    /// <returns>The diagnostics with decisions.</returns>
    public static UpdateDiagnostics Complete(UpdateDiagnostics diagnostics, IReadOnlyList<CarryoverDecision> decisions)
    {
        var byOld = decisions.GroupBy(d => d.OldHoldId).ToDictionary(g => g.Key, g => g.First());
        var holds = diagnostics.OldHolds.Select(h =>
        {
            var decision = byOld.GetValueOrDefault(h.OldHoldId);
            return h with
            {
                Decision = decision?.Kind.ToString(),
                DecidedNewHoldId = decision?.NewHoldId,
                Reason = UpdateDiagnosticsReasons.Of(h, decision, diagnostics.Thresholds),
            };
        }).ToList();
        return diagnostics with { OldHolds = holds };
    }

    private static void LogSummary(ILogger logger, Guid refreshId, UpdateDiagnostics d, string path)
    {
        var linked = d.OldHolds.Count(h => h.DecidedNewHoldId is not null);
        var keptHolds = d.OldHolds.Where(h => h.DecidedNewHoldId is null && h.Decision == nameof(CarryKind.Carried)).ToList();
        var kept = keptHolds.Count;
        var noCandidate = keptHolds.Count(h => h.Candidates.Count == 0);
        var takenApart = keptHolds.Count(h => h.Candidates.Count > 0 && h.Candidates.All(c => !c.Kept));
        logger.LogInformation(
            "Update diagnostics of run {RefreshId} (wall {WallId}, generation {Generation}): {Old} old holds, {Linked} linked, {Kept} kept in place ({NoCandidate} without any candidate, {TakenApart} whose candidates were all dropped), {Discards} detections left out; written to {Path}",
            refreshId, d.WallId, d.StagedGeneration, d.OldHolds.Count, linked, kept, noCandidate, takenApart, d.Discards.Count, path);
        foreach (var group in d.Discards.GroupBy(x => x.Reason).OrderByDescending(g => g.Count()))
        {
            logger.LogInformation("Update diagnostics of run {RefreshId}: {Count} detections left out as {Reason}", refreshId, group.Count(), group.Key);
        }
    }
}
