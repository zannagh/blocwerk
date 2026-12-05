// <copyright file="UpdateDiagnosticsSettings.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Configuration;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>
/// The update diagnostics switch (<c>Blocwerk:UpdateDiagnostics</c>, env <c>BLOCWERK__UPDATEDIAGNOSTICS</c>; off by
/// default): when on, every matching of a panel update writes what it weighed for each old hold and why each detection
/// was left out, as one JSON file per run under <c>update-diagnostics/</c> of the wall-image storage root. Meant for a
/// test server; the files are apart from the capture store, whose sweeps know nothing of them.
/// </summary>
/// <param name="Enabled">Whether runs are recorded.</param>
/// <param name="Folder">The folder the files go to.</param>
public sealed record UpdateDiagnosticsSettings(bool Enabled, string Folder)
{
    /// <summary>The folder under the wall-image storage root.</summary>
    public const string FolderName = "update-diagnostics";

    /// <summary>The configuration key.</summary>
    public const string Key = "Blocwerk:UpdateDiagnostics";

    /// <summary>Reads the switch; anything but a true value leaves it off.</summary>
    /// <param name="configuration">The configuration, or null (off).</param>
    /// <param name="settings">The app settings (for the storage root), or null: then the default root.</param>
    /// <returns>The settings.</returns>
    public static UpdateDiagnosticsSettings Bind(IConfiguration? configuration, BlocwerkSettings? settings) =>
        new(bool.TryParse(configuration?[Key], out var on) && on, Path.Combine(settings?.WallImage.StoragePath ?? "wall-images", FolderName));

    /// <summary>The file of one run.</summary>
    /// <param name="refreshId">The run.</param>
    /// <returns>The path.</returns>
    public string FileOf(Guid refreshId) => Path.Combine(Folder, $"{refreshId:N}.json");
}
