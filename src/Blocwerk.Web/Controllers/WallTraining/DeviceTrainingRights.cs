// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Where a training photo comes from, as the web's "Where is the photo from?" form; read and written.</summary>
/// <param name="Source"><c>NotStated</c>, <c>OwnPhoto</c>, <c>Permission</c>, <c>OpenLicence</c> or <c>Other</c>.</param>
/// <param name="Detail">Who gave permission, or why it may be shared (Permission, Other).</param>
/// <param name="LicenceName">One of the open licences (OpenLicence).</param>
/// <param name="LicenceText">The licence text or notice (OpenLicence).</param>
/// <param name="AuthorCredit">The author to credit (OpenLicence).</param>
/// <param name="Accepted">The statement is ticked.</param>
public sealed record DeviceTrainingRights(
    [property: JsonConverter(typeof(JsonStringEnumConverter<TrainingSource>))] TrainingSource Source,
    string? Detail,
    string? LicenceName,
    string? LicenceText,
    string? AuthorCredit,
    bool Accepted)
{
    /// <summary>The service's statement.</summary>
    public TrainingRights ToRights() => new(Source, Detail, LicenceName, LicenceText, AuthorCredit, Accepted);

    /// <summary>The project's stored statement.</summary>
    public static DeviceTrainingRights From(TrainingRights rights) =>
        new(rights.Source, rights.Detail, rights.LicenceName, rights.LicenceText, rights.AuthorCredit, rights.Accepted);
}
