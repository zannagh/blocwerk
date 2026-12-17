// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>One hold as the Pull tool's marks (<see cref="HoldPullMarks"/>) draw it.</summary>
/// <param name="Id">The hold.</param>
/// <param name="X">Its normalized centre X.</param>
/// <param name="Y">Its normalized centre Y.</param>
/// <param name="Radius">Its drawn radius, normalized (a foot's already shrunk).</param>
/// <param name="Foot">True for a foot without a traced outline (drawn as a square).</param>
/// <param name="Shape">Its traced outline as offsets from the centre, or null.</param>
/// <param name="Pull">Its pull vector, or null for none.</param>
public sealed record HoldPullMark(
    Guid Id, double X, double Y, double Radius, bool Foot, IReadOnlyList<DocumentPoint>? Shape, DocumentPoint? Pull);
