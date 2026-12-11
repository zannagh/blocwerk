// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Apns;

/// <summary>
/// The APNs auth key (token-based, a .p8 from the Apple developer account), bound from the <c>Apns</c> configuration
/// section: environment variables <c>APNS__KEYID</c>, <c>APNS__TEAMID</c>, <c>APNS__PRIVATEKEY</c> (the .p8 text) and
/// optionally <c>APNS__TOPIC</c> (the app's bundle id). Set them only through the deployment's secret (see
/// <c>docs/runbooks/apns.md</c>), never in an appsettings file. While any of the first three is empty, nothing is sent
/// to Apple; device tokens are still stored, so phones are ready once the key is set.
/// </summary>
public sealed class ApnsOptions
{
    /// <summary>The companion app's bundle id, used when <see cref="Topic"/> is not set.</summary>
    public const string DefaultTopic = "me.zannagh.blocwerk.ios";

    /// <summary>The key's id (10 characters, shown next to the key in the developer account).</summary>
    public string KeyId { get; set; } = string.Empty;

    /// <summary>The Apple developer team id.</summary>
    public string TeamId { get; set; } = string.Empty;

    /// <summary>The .p8 file's text: the PEM, the PEM with escaped <c>\n</c>, or only its base64 body.</summary>
    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>The <c>apns-topic</c>: the app's bundle id.</summary>
    public string Topic { get; set; } = DefaultTopic;

    /// <summary>True on the staging copy (<c>Blocwerk:Staging</c>): nothing is sent, whatever the key says; a would-be send is logged.</summary>
    public bool Suppressed { get; set; }

    /// <summary>True when key id, team id and key are all present.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(KeyId)
        && !string.IsNullOrWhiteSpace(TeamId)
        && !string.IsNullOrWhiteSpace(PrivateKey);

    /// <summary>True when pushes may actually go to Apple.</summary>
    public bool CanSend => IsConfigured && !Suppressed;

    /// <summary>The topic to send with: <see cref="Topic"/>, else <see cref="DefaultTopic"/>.</summary>
    public string EffectiveTopic => string.IsNullOrWhiteSpace(Topic) ? DefaultTopic : Topic.Trim();
}
