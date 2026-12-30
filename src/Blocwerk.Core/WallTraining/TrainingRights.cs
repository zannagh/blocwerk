// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallTraining;

/// <summary>Where a photo comes from and whether the statement was ticked.</summary>
public sealed record TrainingRights(
    TrainingSource Source,
    string? Detail,
    string? LicenceName,
    string? LicenceText,
    string? AuthorCredit,
    bool Accepted)
{
    /// <summary>The version of <see cref="TrainingStatement"/> that was shown when it was ticked; it says what the photo may be used for.</summary>
    public int StatementVersion { get; init; } = TrainingStatement.Version;

    public static TrainingRights Of(TrainingProject p) =>
        new(p.Source, p.RightsDetail, p.LicenceName, p.LicenceText, p.AuthorCredit, p.StatementVersion is not null)
        {
            StatementVersion = p.StatementVersion ?? TrainingStatement.Version,
        };

    /// <summary>What is still missing, or null when the statement is complete.</summary>
    public string? Missing() => Source switch
    {
        TrainingSource.NotStated => "Say where the photo comes from.",
        TrainingSource.Permission when Blank(Detail) => "Say who gave you permission.",
        TrainingSource.Other when Blank(Detail) => "Describe why you may share this photo.",
        TrainingSource.OpenLicence when !TrainingStatement.OpenLicences.Contains(LicenceName ?? string.Empty) =>
            "Choose the licence. Other licences go under \"Other\".",
        TrainingSource.OpenLicence when Blank(LicenceText) => "Add the licence text or the notice that came with the photo.",
        TrainingSource.OpenLicence when Blank(AuthorCredit) => "Name the author to credit.",
        _ => Accepted ? null : "Tick the statement.",
    };

    public void ApplyTo(TrainingProject p, DateTimeOffset now)
    {
        var open = Source == TrainingSource.OpenLicence;
        p.Source = Source;
        p.RightsDetail = Source is TrainingSource.Permission or TrainingSource.Other ? Clip(Detail, 1000) : null;
        p.LicenceName = open ? LicenceName : null;
        p.LicenceText = open ? Clip(LicenceText, 4000) : null;
        p.AuthorCredit = open ? Clip(AuthorCredit, 300) : null;
        p.StatementVersion = StatementVersion;
        p.StatementAcceptedAt = now;
    }

    private static bool Blank(string? value) => string.IsNullOrWhiteSpace(value);

    private static string? Clip(string? value, int length)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: > 0 } ? trimmed[..Math.Min(trimmed.Length, length)] : null;
    }
}
