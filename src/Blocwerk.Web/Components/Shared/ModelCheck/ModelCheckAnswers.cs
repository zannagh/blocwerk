// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Web.Components.Shared.ModelCheck;

/// <summary>
/// What a person has said so far about a scan's proposed 3D model: the wall's angle, and for each piece the scan is not
/// sure of whether it is part of the wall. There is no default for a piece: one left out cannot be added later.
/// </summary>
/// <param name="proposal">The model the answers are about.</param>
public sealed class ModelCheckAnswers(ScanModelProposal proposal)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, NumberHandling = JsonNumberHandling.Strict,
    };

    private readonly Dictionary<string, bool> pieces = new(StringComparer.Ordinal);

    /// <summary>The model the answers are about.</summary>
    public Guid ModelId => proposal.ModelId;

    /// <summary>The main surface's angle, 0 to 90; the measured one until it is changed.</summary>
    public int Angle { get; private set; } = proposal.AngleDeg;

    /// <summary>The pieces without an answer, in the page's order.</summary>
    public IReadOnlyList<ScanProposalFacet> Open => [.. proposal.Unsure.Where(p => !pieces.ContainsKey(p.Id))];

    /// <summary>Whether the piece is part of the wall; null while it has no answer.</summary>
    /// <param name="id">The piece.</param>
    public bool? this[string id] => pieces.TryGetValue(id, out var keep) ? keep : null;

    /// <summary>Answers for one piece.</summary>
    /// <param name="id">The piece.</param>
    /// <param name="keep">Whether it is part of the wall.</param>
    public void Answer(string id, bool keep) => pieces[id] = keep;

    /// <summary>Sets the angle, held within 0 to 90.</summary>
    /// <param name="angle">Degrees from vertical.</param>
    public void Turn(int angle) => Angle = Math.Clamp(angle, 0, 90);

    /// <summary>The decision to send. An angle nobody changed is sent as none, so that the measured one is kept as measured.</summary>
    /// <returns>The confirmation, for this model only.</returns>
    public ScanModelConfirmation ToConfirmation() => new(Angle == proposal.AngleDeg ? null : Angle, Ids(true), ModelId);

    /// <summary>The answers as text, for the browser to keep over a reload.</summary>
    /// <returns>What <see cref="Read"/> takes back.</returns>
    public string Write() => JsonSerializer.Serialize(new Kept(ModelId, Angle, Ids(true), Ids(false)), Json);

    /// <summary>Takes kept answers back, all of them or none: they must be about this model and its pieces.</summary>
    /// <param name="text">What the browser kept; anything may stand there.</param>
    /// <returns>Whether they were taken.</returns>
    public bool Read(string? text)
    {
        Kept? kept;
        try
        {
            kept = string.IsNullOrEmpty(text) ? null : JsonSerializer.Deserialize<Kept>(text, Json);
        }
        catch (JsonException)
        {
            return false;
        }

        if (kept is not { Keep: { } keep, Leave: { } leave } || kept.Model != ModelId || kept.Angle is < 0 or > 90)
        {
            return false;
        }

        var ids = keep.Concat(leave).ToList();
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Count || ids.Exists(id => proposal.Unsure.All(p => p.Id != id)))
        {
            return false;
        }

        pieces.Clear();
        keep.ForEach(id => pieces[id] = true);
        leave.ForEach(id => pieces[id] = false);
        Angle = kept.Angle;
        return true;
    }

    private List<string> Ids(bool keep) => [.. proposal.Unsure.Select(p => p.Id).Where(id => this[id] == keep)];

    private sealed record Kept(Guid Model, int Angle, List<string> Keep, List<string> Leave);
}
