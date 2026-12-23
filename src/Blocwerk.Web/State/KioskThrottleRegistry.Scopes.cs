// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Authentication.Endpoints;

namespace Blocwerk.Web.State;

/// <content>What each kind of attempt counts against.</content>
public sealed partial class KioskThrottleRegistry
{
    /// <summary>How long a wrong PIN counts in the slow counters.</summary>
    public static readonly TimeSpan SlowWindow = TimeSpan.FromHours(12);

    /// <summary>
    /// The scopes a PIN attempt counts against: the targeted member, and the DEVICE across every member, each over a
    /// short time and over <see cref="SlowWindow"/>.
    /// </summary>
    /// <remarks>
    /// The member's counters key on the WALL, not on the kiosk key: a wall may have several keys, and the member has one
    /// PIN there. The device's key on the registration's <c>DeviceId</c>, NOT on the kiosk key: a wall may register
    /// several tablets with the SAME key, and keying on the key would put them all in one bucket, so somebody guessing
    /// at the tablet by the door would lock out the one upstairs. The id is random per registration and comes off the
    /// device cookie the caller already validated.
    /// <para>
    /// The short counters escalate; the slow ones do not: once a slow one is full, each further wrong PIN costs a flat
    /// pause, so a member whose counter somebody else filled waits <see cref="MaxLockout"/> at most.
    /// </para>
    /// <para>
    /// A right PIN clears the member's own counters. It says nothing about the other tries on that tablet, so the
    /// device's counters only get this one try back. The same for a member without a PIN.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<KioskThrottleScope> PinScopes(Guid wallId, Guid deviceId, Guid targetUserId)
    {
        var member = $"pin:{wallId:N}:{targetUserId:N}";
        var device = $"pindev:{deviceId:N}";
        return
        [
            new KioskThrottleScope(member, MaxAttempts, Window, Lockout),

            // Deliberately looser per attempt and harsher per lockout: a member re-typing their own
            // PIN must not trip it, while a device working through the picker hits it quickly.
            new KioskThrottleScope(device, 15, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(5), ClearedBySuccess: false),
            new KioskThrottleScope($"{member}:slow", 20, SlowWindow, TimeSpan.FromMinutes(30), Flat: true, Sliding: true),
            new KioskThrottleScope(
                $"{device}:slow", 40, SlowWindow, TimeSpan.FromMinutes(10), Flat: true, Sliding: true, ClearedBySuccess: false),
        ];
    }

    /// <summary>
    /// The two scopes a registration attempt counts against.
    /// </summary>
    /// <remarks>
    /// The client address is NOT trustworthy here and the second scope is what makes that survivable.
    /// The app honours <c>X-Forwarded-For</c> from any client (<c>KnownProxies</c>/
    /// <c>KnownIPNetworks</c> are both cleared, app-wide, so the real client address is visible behind
    /// the reverse proxy), which cuts both ways: an attacker rotates the header and never trips the
    /// per-address counter, and a spoofed header carrying the PROXY's address locks out every
    /// legitimate device, since that is the address all real traffic appears to come from. So the
    /// per-address scope is kept only because it slows a naive attacker, and the GLOBAL scope — which
    /// keys on nothing the client can influence — is the actual cap. Its budget is sized for the fact
    /// that registration is a rare, deliberate act by a wall admin standing at the tablet.
    /// </remarks>
    public static IReadOnlyList<KioskThrottleScope> RegistrationScopes(IPAddress? clientAddress)
    {
        return
        [
            new KioskThrottleScope($"reg:{FeedAddress.PartitionOf(clientAddress)}", MaxAttempts, Window, Lockout),
            new KioskThrottleScope("reg:global", 20, TimeSpan.FromMinutes(10), Lockout),
        ];
    }

    // There is deliberately NO scope here for CREATING a pairing code, and this registry is the
    // wrong tool for that job. Nothing is guessed when a tablet asks for a code, so there is nothing
    // for an exponential backoff to bound — while the damage of getting it wrong is total, because
    // the only scope available is a global one (a pairing is created inside the tablet's circuit,
    // where there is no client address to key on) and a global counter that escalates and is never
    // reset locks every tablet in the installation out at the rate of one request per lockout. That
    // is exactly what it used to do. The cap that belongs there is on how many pairings are LIVE at
    // once, which cannot accumulate and expires by itself: KioskPairingRegistry.MaxLivePairings.

    /// <summary>
    /// The scopes a TYPED six-digit pairing code counts against, in the wall-settings card. The
    /// space is 10^6 — small enough that an unbounded form field would be a real attack — and this
    /// is what bounds it.
    /// </summary>
    /// <remarks>
    /// The per-USER scope is the cap that actually holds, and it is stronger than anything the
    /// registration path can manage: typing a code requires being signed in, so the key is an
    /// authenticated user id rather than a header the caller writes for themselves. A determined
    /// guesser needs an account per bucket, and every bucket they burn is attributable.
    /// <para>
    /// The per-CODE scope covers the other shape: not "find any pairing" but "grind at the ONE code
    /// I saw on the screen across the gym". It keys on the guessed code, which the caller does
    /// control, so it cannot bound a guesser walking the space — that is the per-user scope's job —
    /// but it does stop a specific waiting tablet being targeted, and it costs nothing.
    /// </para>
    /// <para>
    /// The per-code scope is FLAT, and the per-user one is not. Its key is attacker-controlled —
    /// anybody who can read the six digits off the tablet can spend that code's five attempts — so
    /// letting it escalate would hand a bystander a half-hour denial of service against the tablet
    /// legitimately waiting, from a code they were always able to see. A flat minute still stops the
    /// grinding it exists to stop, and a code only lives three of them.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<KioskThrottleScope> PairingGuessScopes(Guid actingUserId, string? code)
    {
        return
        [
            new KioskThrottleScope($"pairguess:{actingUserId:N}", MaxAttempts, Window, Lockout),
            new KioskThrottleScope($"pairguess:code:{code ?? "empty"}", MaxAttempts, Window, Lockout, Flat: true),
        ];
    }
}
