// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Configuration;

/// <summary>
/// The instance switch for public walls (<c>Blocwerk:PublicWalls:Enabled</c>, env <c>BLOCWERK__PUBLICWALLS__ENABLED</c>),
/// off by default. With it off no wall can be made public, a wall whose flag is set reads as a private wall, and the
/// anonymous read routes admit nobody they did not admit before.
/// </summary>
/// <remarks>
/// The switch cannot be read as on without its start-up check: <see cref="Read"/> is the only way to an enabled value, and
/// it refuses an empty <c>Blocwerk:Server:TrustedProxies</c>, and any listed network wider than /8 (IPv4) or /16 (IPv6)
/// (any sender's <c>X-Forwarded-For</c> would be believed, so every per-address limit could be dodged), unless <c>BLOCWERK__PUBLICWALLS__ALLOWUNTRUSTEDPROXY=true</c> says the app is
/// reachable only through its proxy.
/// </remarks>
public sealed class PublicWallsSettings
{
    /// <summary>The environment variable of the switch.</summary>
    public const string EnabledVariable = "BLOCWERK__PUBLICWALLS__ENABLED";

    /// <summary>The environment variable of the opt-out from the trusted-proxy check.</summary>
    public const string AllowUntrustedProxyVariable = "BLOCWERK__PUBLICWALLS__ALLOWUNTRUSTEDPROXY";

    /// <summary>The shortest IPv4 prefix a trusted proxy network may have while the switch is on.</summary>
    public const int MinIPv4Prefix = 8;

    /// <summary>The shortest IPv6 prefix a trusted proxy network may have while the switch is on.</summary>
    public const int MinIPv6Prefix = 16;

    // ::ffff:0.0.0.0, the first address of the IPv4-mapped range, and the bits before its IPv4 part.
    private const int MappedIPv4Bits = 96;

    private static readonly IPAddress MappedIPv4Zero = IPAddress.Parse("::ffff:0.0.0.0");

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
    /// <exception cref="InvalidOperationException">The switch is on and no trusted proxy is listed, or one too wide.</exception>
    public static PublicWallsSettings Checked(bool enabled, bool allowUntrustedProxy, IReadOnlyList<string> trustedProxies)
    {
        if (enabled && !allowUntrustedProxy)
        {
            if (trustedProxies.Count == 0)
            {
                throw new InvalidOperationException(
                    $"{EnabledVariable} is on but Blocwerk:Server:TrustedProxies is empty, so any sender's X-Forwarded-For is believed "
                    + "and per-address limits can be dodged. List the reverse proxy's address or network, or set "
                    + $"{AllowUntrustedProxyVariable}=true if the app is reachable only through it.");
            }

            // One wide network trusts (nearly) every sender whatever else is listed, and two halves do so together.
            if (trustedProxies.FirstOrDefault(IsTooWide) is { } wide)
            {
                throw new InvalidOperationException(
                    $"{EnabledVariable} is on but Blocwerk:Server:TrustedProxies lists '{wide}', a network wider than "
                    + $"/{MinIPv4Prefix} (IPv4, also as an IPv4-mapped ::ffff: network) or /{MinIPv6Prefix} (IPv6): senders in it could forge X-Forwarded-For and dodge "
                    + "per-address limits. List the reverse proxy's own address or a narrower network, or set "
                    + $"{AllowUntrustedProxyVariable}=true if the app is reachable only through its proxy.");
            }
        }

        return new PublicWallsSettings(enabled, allowUntrustedProxy);
    }

    /// <summary>
    /// Whether a limit per client address can hold: the same rule the switch checks at start, for features that stay off
    /// instead of stopping the start.
    /// </summary>
    public static bool AddressIsBelievable(bool allowUntrustedProxy, IReadOnlyList<string> trustedProxies) =>
        allowUntrustedProxy || (trustedProxies.Count > 0 && !trustedProxies.Any(IsTooWide));

    // A network entry whose prefix is shorter than the minimum for its family. An IPv4-mapped IPv6 network
    // (::ffff:a.b.c.d/n, which is how a dual-stack socket reports an IPv4 sender) is judged as the IPv4 network it is, and
    // any IPv6 network that holds the whole mapped range holds every IPv4 sender. An entry that is no network, or does
    // not parse, is not judged here: the forwarded-headers set-up refuses a malformed one on its own.
    private static bool IsTooWide(string entry)
    {
        var slash = entry.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0
            || !IPAddress.TryParse(entry.AsSpan(0, slash).Trim(), out var address)
            || !int.TryParse(entry.AsSpan(slash + 1).Trim(), out var prefix))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return prefix < MinIPv4Prefix;
        }

        return HoldsTheMappedRange(address.GetAddressBytes(), prefix) ? prefix < MappedIPv4Bits + MinIPv4Prefix : prefix < MinIPv6Prefix;
    }

    // True when the IPv6 network overlaps ::ffff:0.0.0.0/96 from its start: its first bits (up to 96) are the mapped
    // range's own, so it is that range, a part of it, or a network around it.
    private static bool HoldsTheMappedRange(byte[] network, int prefix)
    {
        var mapped = MappedIPv4Zero.GetAddressBytes();
        var bits = Math.Clamp(prefix, 0, MappedIPv4Bits);
        for (var bit = 0; bit < bits; bit++)
        {
            var mask = (byte)(0x80 >> (bit % 8));
            if ((network[bit / 8] & mask) != (mapped[bit / 8] & mask))
            {
                return false;
            }
        }

        return true;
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
