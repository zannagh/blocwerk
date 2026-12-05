// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>Where the photo comes from, as its owner stated it at confirm.</summary>
/// <param name="Source">OwnPhoto, Permission, OpenLicence or Other.</param>
/// <param name="Detail">Who gave permission, or what applies for "other".</param>
/// <param name="LicenceName">CC0, CC BY or CC BY-SA.</param>
/// <param name="LicenceText">The licence text or notice.</param>
/// <param name="AuthorCredit">The author to credit.</param>
/// <param name="StatementVersion">The version of the statement accepted.</param>
/// <param name="StatementText">Its text.</param>
/// <param name="AcceptedAt">When it was accepted.</param>
public sealed record BundleRights(
    string Source,
    string? Detail,
    string? LicenceName,
    string? LicenceText,
    string? AuthorCredit,
    int? StatementVersion,
    string StatementText,
    DateTimeOffset? AcceptedAt);
