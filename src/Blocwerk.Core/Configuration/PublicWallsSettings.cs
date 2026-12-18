// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Configuration;

/// <summary>
/// The instance switch for public walls (<c>Blocwerk:PublicWalls:Enabled</c>, env <c>BLOCWERK__PUBLICWALLS__ENABLED</c>),
/// off by default. With it off no wall can be made public, a wall whose flag is set reads as a private wall, and the
/// anonymous read routes admit nobody they did not admit before.
/// </summary>
/// <remarks>
/// The switch cannot be read as on without its start-up check: <see cref="Read"/> is the only way to an enabled value, and
/// it refuses an empty <c>Blocwerk:Server:TrustedProxies</c> (any sender's <c>X-Forwarded-For</c> would be believed, so
/// every per-address limit could be dodged) unless <c>BLOCWERK__PUBLICWALLS__ALLOWUNTRUSTEDPROXY=true</c> says the app is
/// reachable only through its proxy.
/// </remarks>
public sealed class PublicWallsSettings
{
    /// <summary>The environment variable of the switch.</summary>
    public const string EnabledVariable = "BLOCWERK__PUBLICWALLS__ENABLED";

    /// <summary>The environment variable of the opt-out from the trusted-proxy check.</summary>
    public const string AllowUntrustedProxyVariable = "BLOCWERK__PUBLICWALLS__ALLOWUNTRUSTEDPROXY";

    private PublicWallsSettings(bool enabled, bool allowUntrustedProxy)
    {
        Enabled = enabled;
        AllowUntrustedProxy = allowUntrustedProxy;
    }

    /// <summary>Gets the settings of an instance without public walls.</summary>
    public static PublicWallsSettings Off { get; } = new(false, false);

    /// <summary>Gets a value indicating whether walls can be made public and public walls are read by anyone.</summary>
    public bool Enabled { get; }

    /// <summary>Gets a value indicating whether the instance may run public walls with no trusted proxy listed.</summary>
    public bool AllowUntrustedProxy { get; }

    /// <summary>Reads the switch and runs its start-up check.</summary>
    /// <param name="section">The <c>Blocwerk</c> configuration section.</param>
    /// <param name="trustedProxies">The configured <c>Blocwerk:Server:TrustedProxies</c>.</param>
    /// <returns>The settings; enabled only when the check passed.</returns>
    /// <exception cref="InvalidOperationException">The switch is on and no trusted proxy is listed.</exception>
    public static PublicWallsSettings Read(IConfiguration section, IReadOnlyList<string> trustedProxies)
    {
        var enabled = Flag(section["PublicWalls:Enabled"] ?? Environment.GetEnvironmentVariable(EnabledVariable), EnabledVariable);
        var allow = Flag(
            section["PublicWalls:AllowUntrustedProxy"] ?? Environment.GetEnvironmentVariable(AllowUntrustedProxyVariable),
            AllowUntrustedProxyVariable);
        return Checked(enabled, allow, trustedProxies);
    }

    /// <summary>The settings for the given values, after the same check <see cref="Read"/> runs.</summary>
    /// <param name="enabled">Whether the switch is on.</param>
    /// <param name="allowUntrustedProxy">The opt-out from the trusted-proxy check.</param>
    /// <param name="trustedProxies">The configured trusted proxies.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="InvalidOperationException">The switch is on and no trusted proxy is listed.</exception>
    public static PublicWallsSettings Checked(bool enabled, bool allowUntrustedProxy, IReadOnlyList<string> trustedProxies)
    {
        // A network of prefix length 0 lists every sender, which is the empty list by another name.
        var listed = trustedProxies.Any(entry => !entry.Trim().EndsWith("/0", StringComparison.Ordinal));
        if (enabled && !listed && !allowUntrustedProxy)
        {
            throw new InvalidOperationException(
                $"{EnabledVariable} is on but Blocwerk:Server:TrustedProxies lists no proxy, so any sender's X-Forwarded-For is believed "
                + "and per-address limits can be dodged. List the reverse proxy's address or network, or set "
                + $"{AllowUntrustedProxyVariable}=true if the app is reachable only through it.");
        }

        return new PublicWallsSettings(enabled, allowUntrustedProxy);
    }

    // A value that is neither true nor false stops the start: reading a typo as "off" would hide the mistake, and reading
    // it as "on" would publish.
    private static bool Flag(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return bool.TryParse(value.Trim(), out var flag)
            ? flag
            : throw new InvalidOperationException($"{name}: '{value}' is not true or false.");
    }
}
