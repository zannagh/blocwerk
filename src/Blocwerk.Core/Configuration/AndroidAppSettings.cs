// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Configuration;

/// <summary>
/// The signing keys of the Android app this site vouches for (<c>Blocwerk:AndroidApp:CertFingerprints</c>, env
/// <c>BLOCWERK__ANDROIDAPP__CERTFINGERPRINTS</c>, several separated by commas): the SHA-256 certificate fingerprints in
/// <c>/.well-known/assetlinks.json</c>. Empty for none. A value that is no fingerprint stops the start: skipping it
/// would leave the app with the browser's bar without anybody noticing.
/// </summary>
public static partial class AndroidAppSettings
{
    /// <summary>The configuration key, under the <c>Blocwerk</c> section.</summary>
    public const string Key = "AndroidApp:CertFingerprints";

    /// <summary>The environment variable.</summary>
    public const string EnvironmentVariable = "BLOCWERK__ANDROIDAPP__CERTFINGERPRINTS";

    /// <summary>The fingerprints as Android writes them: upper case, the 32 bytes separated by colons.</summary>
    /// <param name="values">The configured values, with or without colons.</param>
    /// <returns>Each fingerprint once.</returns>
    public static IReadOnlyList<string> Parse(IEnumerable<string> values) => values.Select(Normalize).Distinct().ToList();

    private static string Normalize(string value)
    {
        var trimmed = value.Trim();
        if (!Fingerprint().IsMatch(trimmed))
        {
            throw new InvalidOperationException(
                $"{EnvironmentVariable}: '{value}' is not a SHA-256 certificate fingerprint "
                + "(32 bytes in hex, as keytool prints them: AB:CD:...).");
        }

        var hex = trimmed.Replace(":", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        return string.Join(':', hex.Chunk(2).Select(pair => new string(pair)));
    }

    // All colons or none; "\z" and not "$", which allows a line break after the value.
    [GeneratedRegex(@"^(?:[0-9a-f]{64}|[0-9a-f]{2}(?::[0-9a-f]{2}){31})\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Fingerprint();
}
