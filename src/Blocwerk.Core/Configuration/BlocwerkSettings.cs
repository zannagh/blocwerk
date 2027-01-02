using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Newtonsoft.Json;

namespace Blocwerk.Core.Configuration;

public class BlocwerkSettings
{
    public string JwtKey { get; private set; } = string.Empty;

    /// <summary>
    /// True on the anonymised staging copy (<c>Blocwerk:Staging</c>, env <c>BLOCWERK__STAGING=true</c>): a visible
    /// banner, no indexing, and no outgoing e-mail or web push whatever their settings say. Off by default.
    /// </summary>
    public bool Staging { get; private set; }

    /// <summary>
    /// True on the project's own server (<c>Blocwerk:OfficialInstance</c>, env <c>BLOCWERK__OFFICIALINSTANCE=true</c>):
    /// a signed-out visitor at "/" sees the landing page, and its Features, Docs and gym-owner pages exist. Off by
    /// default, so a self-hosted server looks as it always did.
    /// </summary>
    public bool OfficialInstance { get; private set; }

    /// <summary>
    /// The App Store page of the app (<c>Blocwerk:AppStoreUrl</c>, env <c>BLOCWERK__APPSTOREURL</c>); null while unset
    /// or not an absolute https address. The landing page shows its App Store badge only when this is set.
    /// </summary>
    public string? AppStoreUrl { get; private set; }

    public TimeSpan JwtTokenLifetime { get; private set; } = TimeSpan.FromHours(1);

    public OAuthProviderSettings GitHubOAuth { get; private set; } = new();

    public OAuthProviderSettings GoogleOAuth { get; private set; } = new();

    public OAuthProviderSettings MicrosoftOAuth { get; private set; } = new();

    public ServerSettings Server { get; private set; } = new();

    public PostgresSettings Postgres { get; private set; } = new();

    /// <summary>
    /// Optional read-only source Postgres (e.g. production) used ONCE in Development by
    /// <c>DevDataImporter</c> to clone data into the isolated dev database. Null when unset.
    /// </summary>
    public PostgresSettings? DevImport { get; private set; }

    public HoldDetectionSettings HoldDetection { get; private set; } = new();

    public BetaVideoSettings BetaVideo { get; private set; } = new();

    public WallImageSettings WallImage { get; private set; } = new();

    public TrainingSettings Training { get; private set; } = new();

    public HoldModelSettings HoldModels { get; private set; } = new();

    public HoldScanSettings HoldScans { get; private set; } = new();

    /// <summary>
    /// Outgoing SMTP mail settings. Vaultwarden-style: everything is env-configurable
    /// (<c>SMTP__HOST</c>, <c>SMTP__PORT</c>, ...). Empty by default; features must gate on
    /// <see cref="SmtpSettings.IsConfigured"/> before attempting to send.
    /// </summary>
    public SmtpSettings Smtp { get; private set; } = new();

    /// <summary>
    /// Where the e-mail about a new request for a gym goes: env <c>GYMS__REQUESTEMAIL</c>, by default the operator's
    /// address. Set but empty sends none.
    /// </summary>
    public string GymRequestEmail { get; private set; } = BlocwerkContact.Email;

    /// <summary>
    /// The wall-geometry compute worker (solve + textures for glyph walls): env
    /// <c>GEOMETRYSERVICE__URL</c> / <c>GEOMETRYSERVICE__APIKEY</c>. Empty URL = in-app capture is off.
    /// </summary>
    public ComputeServiceSettings GeometryService { get; private set; } = new();

    /// <summary>
    /// Texture options sent to the geometry worker (<c>GEOMETRYSERVICE__TEXTURES__MMPERPX</c> / <c>__MAXSIDEPX</c> /
    /// <c>__JPEGQUALITY</c>); none set = no <c>options</c> part, the worker's defaults.
    /// </summary>
    public GeometryTextureSettings GeometryTextures { get; private set; } = new();

    /// <summary>
    /// The Gaussian-splat worker (photo-real 3D view): env <c>SPLATSERVICE__URL</c> / <c>SPLATSERVICE__APIKEY</c>.
    /// Setting the URL is the opt-in: every capture then also trains a photo-real view. Its job
    /// timeout defaults to 4 h (training is slow) instead of the geometry worker's 30 min.
    /// </summary>
    public ComputeServiceSettings SplatService { get; private set; } = new();

    /// <summary>
    /// Training steps per splat job (<c>SPLATSERVICE__MAXSTEPS</c>); null = the worker's default (15000).
    /// Lower it for quick trial runs.
    /// </summary>
    public int? SplatMaxSteps { get; private set; }

    /// <summary>Opt-in authentication features; everything in it is off by default.</summary>
    public AuthSettings Auth { get; private set; } = new();

    public List<string> AdminIdentifiers { get; private set; } = [];

    /// <summary>
    /// Accounts nobody else sees (<c>Blocwerk:HiddenUserIds</c>, env <c>BLOCWERK__HIDDENUSERIDS</c>): comma-separated
    /// user ids. See <see cref="Access.HiddenAccountList"/>.
    /// </summary>
    public Access.HiddenAccountList HiddenAccounts { get; private set; } = Access.HiddenAccountList.None;

    /// <summary>
    /// Words refused in text people write on top of the built-in list (<c>Blocwerk:ProhibitedWords</c>, env
    /// <c>BLOCWERK__PROHIBITEDWORDS</c>): comma-separated. See <see cref="Moderation.ProhibitedWordList"/>.
    /// </summary>
    public Moderation.ProhibitedWordList ProhibitedWords { get; private set; } = new(null);

    /// <summary>
    /// The demo wall anyone may read without an account (<c>Blocwerk:DemoWallId</c>, env <c>BLOCWERK__DEMOWALLID</c>);
    /// null for none. See <see cref="Access.DemoWallSetting"/>.
    /// </summary>
    public Guid? DemoWallId { get; private set; }

    /// <summary>
    /// The Android app's signing keys, as fingerprints; empty for none. See <see cref="AndroidAppSettings"/>.
    /// </summary>
    public IReadOnlyList<string> AndroidCertFingerprints { get; private set; } = [];

    /// <summary>
    /// The instance switch for public walls (<c>Blocwerk:PublicWalls:Enabled</c>, env
    /// <c>BLOCWERK__PUBLICWALLS__ENABLED</c>), off by default. See <see cref="PublicWallsSettings"/>.
    /// </summary>
    public PublicWallsSettings PublicWalls { get; private set; } = PublicWallsSettings.Off;

    /// <summary>
    /// Brings the old wall editor back on all walls, without a release, until its code is removed
    /// (<c>Blocwerk:OldWallEditor</c>). Off by default.
    /// </summary>
    public bool OldWallEditor { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="BlocwerkSettings"/> class.
    /// </summary>
    [System.Text.Json.Serialization.JsonConstructor]
    [JsonConstructor]
    public BlocwerkSettings()
    {
    }

    public BlocwerkSettings(IConfiguration configuration)
    {
        var section = configuration.GetSection("Blocwerk");

        var jwtKey = section["JwtKey"];
        if (string.IsNullOrEmpty(jwtKey))
        {
            jwtKey = Environment.GetEnvironmentVariable("JWT__KEY");
        }

        JwtKey = string.IsNullOrEmpty(jwtKey) ? GenerateRandomKey() : jwtKey;

        Staging = bool.TryParse(
            section["Staging"] ?? Environment.GetEnvironmentVariable("BLOCWERK__STAGING"),
            out var staging) && staging;

        OfficialInstance = bool.TryParse(
            section["OfficialInstance"] ?? Environment.GetEnvironmentVariable("BLOCWERK__OFFICIALINSTANCE"),
            out var official) && official;

        var appStoreUrl = section["AppStoreUrl"] ?? Environment.GetEnvironmentVariable("BLOCWERK__APPSTOREURL");
        AppStoreUrl = Uri.TryCreate(appStoreUrl?.Trim(), UriKind.Absolute, out var store) && store.Scheme == Uri.UriSchemeHttps
            ? store.AbsoluteUri
            : null;

        if (TimeSpan.TryParse(
                section["JwtTokenLifetime"] ?? Environment.GetEnvironmentVariable("SECURITY__TOKENLIFETIME"),
                out var lifetime))
        {
            JwtTokenLifetime = lifetime;
        }

        HiddenAccounts = new Access.HiddenAccountList(
            section[Access.HiddenAccountList.Key]
            ?? Environment.GetEnvironmentVariable(Access.HiddenAccountList.EnvironmentVariable));

        ProhibitedWords = new Moderation.ProhibitedWordList(
            section[Moderation.ProhibitedWordList.Key]
            ?? Environment.GetEnvironmentVariable(Moderation.ProhibitedWordList.EnvironmentVariable));

        DemoWallId = Access.DemoWallSetting.Parse(
            section[Access.DemoWallSetting.Key]
            ?? Environment.GetEnvironmentVariable(Access.DemoWallSetting.EnvironmentVariable));

        AndroidCertFingerprints = AndroidAppSettings.Parse(
            ConfigurationLists.Read(section, AndroidAppSettings.Key, AndroidAppSettings.EnvironmentVariable));

        Server = new ServerSettings
        {
            Url = section["Server:Url"]
                  ?? Environment.GetEnvironmentVariable("SERVER__URL")
                  ?? "https://localhost:5001",
            Port = int.TryParse(
                section["Server:Port"] ?? Environment.GetEnvironmentVariable("SERVER__PORT"),
                out var port)
                ? port
                : 5001,
            TrustedProxies = ConfigurationLists.Read(section, "Server:TrustedProxies", "SERVER__TRUSTEDPROXIES"),
        };

        PublicWalls = PublicWallsSettings.Read(section, Server.TrustedProxies);

        OldWallEditor = bool.TryParse(
            section["OldWallEditor"] ?? Environment.GetEnvironmentVariable("BLOCWERK__OLDWALLEDITOR"),
            out var oldWallEditor) && oldWallEditor;

        Postgres = new PostgresSettings
        {
            Host = section["Postgres:Host"] ?? Environment.GetEnvironmentVariable("POSTGRES__HOST") ?? "localhost",
            Port = int.TryParse(
                section["Postgres:Port"] ?? Environment.GetEnvironmentVariable("POSTGRES__PORT"),
                out var pgPort)
                ? pgPort
                : 5051,
            Database = section["Postgres:Database"] ?? Environment.GetEnvironmentVariable("POSTGRES__DATABASE") ?? "blocwerk",
            Username = section["Postgres:Username"] ?? Environment.GetEnvironmentVariable("POSTGRES__USERNAME") ?? "postgres",
            Password = section["Postgres:Password"] ?? Environment.GetEnvironmentVariable("POSTGRES__PASSWORD") ?? string.Empty,
            MaxPoolSize = int.TryParse(
                section["Postgres:MaxPoolSize"] ?? Environment.GetEnvironmentVariable("POSTGRES__MAXPOOLSIZE"),
                out var maxPoolSize)
                ? maxPoolSize
                : PostgresSettings.DefaultMaxPoolSize,
            IdleLifetimeSeconds = int.TryParse(
                section["Postgres:IdleLifetimeSeconds"] ?? Environment.GetEnvironmentVariable("POSTGRES__IDLELIFETIMESECONDS"),
                out var idleLifetime)
                ? idleLifetime
                : PostgresSettings.DefaultIdleLifetimeSeconds,
        };

        var importHost = section["DevImport:Postgres:Host"]
                         ?? Environment.GetEnvironmentVariable("BLOCWERK_DEV_IMPORT__HOST");
        if (!string.IsNullOrWhiteSpace(importHost))
        {
            DevImport = new PostgresSettings
            {
                Host = importHost,
                Port = int.TryParse(
                    section["DevImport:Postgres:Port"] ?? Environment.GetEnvironmentVariable("BLOCWERK_DEV_IMPORT__PORT"),
                    out var importPort)
                    ? importPort
                    : 5432,
                Database = section["DevImport:Postgres:Database"] ?? Environment.GetEnvironmentVariable("BLOCWERK_DEV_IMPORT__DATABASE") ?? "blocwerk",
                Username = section["DevImport:Postgres:Username"] ?? Environment.GetEnvironmentVariable("BLOCWERK_DEV_IMPORT__USERNAME") ?? "postgres",
                Password = section["DevImport:Postgres:Password"] ?? Environment.GetEnvironmentVariable("BLOCWERK_DEV_IMPORT__PASSWORD") ?? string.Empty,
            };
        }

        HoldDetection = HoldDetectionSettings.Bind(section);

        BetaVideo = new BetaVideoSettings
        {
            StoragePath = section["BetaVideo:StoragePath"]
                          ?? Environment.GetEnvironmentVariable("BETAVIDEO__STORAGEPATH")
                          ?? "beta-videos",
            TargetVideoBitsPerSecond = ParseBytes(section["BetaVideo:TargetVideoBitsPerSecond"], "BETAVIDEO__TARGETVIDEOBITSPERSECOND", 3_000_000),
            MaxUploadBytes = ParseBytes(section["BetaVideo:MaxUploadBytes"], "BETAVIDEO__MAXUPLOADBYTES", 4L * 1024 * 1024 * 1024),
            MaxEncodeSeconds = (int)ParseBytes(section["BetaVideo:MaxEncodeSeconds"], "BETAVIDEO__MAXENCODESECONDS", 600),
            QuotaBytes = ParseBytes(section["BetaVideo:QuotaBytes"], "BETAVIDEO__QUOTABYTES", 10L * 1024 * 1024 * 1024),
            QuotaWindowDays = (int)ParseBytes(section["BetaVideo:QuotaWindowDays"], "BETAVIDEO__QUOTAWINDOWDAYS", 30),
            FfmpegPath = section["BetaVideo:FfmpegPath"] ?? Environment.GetEnvironmentVariable("BETAVIDEO__FFMPEGPATH") ?? "ffmpeg",
            FfprobePath = section["BetaVideo:FfprobePath"] ?? Environment.GetEnvironmentVariable("BETAVIDEO__FFPROBEPATH") ?? "ffprobe",
            HlsSegmentSeconds = (int)ParseBytes(section["BetaVideo:HlsSegmentSeconds"], "BETAVIDEO__HLSSEGMENTSECONDS", 4),
            HlsLadder = BetaVideoSettings.ParseLadder(
                section["BetaVideo:HlsLadder"] ?? Environment.GetEnvironmentVariable("BETAVIDEO__HLSLADDER")),
        };

        var shapeDefaults = new HoldModelSettings();
        HoldModels = new HoldModelSettings
        {
            MaxBytesPerWall = ParseBytes(section["HoldModels:MaxBytesPerWall"], "HOLDMODELS__MAXBYTESPERWALL", shapeDefaults.MaxBytesPerWall),
            MaxTotalBytes = ParseBytes(section["HoldModels:MaxTotalBytes"], "HOLDMODELS__MAXTOTALBYTES", shapeDefaults.MaxTotalBytes),
            UploadsPerHour = ParseBytes(section["HoldModels:UploadsPerHour"], "HOLDMODELS__UPLOADSPERHOUR", shapeDefaults.UploadsPerHour),
            MinFreeDiskBytes = ParseBytes(section["HoldModels:MinFreeDiskBytes"], "HOLDMODELS__MINFREEDISKBYTES", shapeDefaults.MinFreeDiskBytes),
        };

        var scanDefaults = new HoldScanSettings();
        HoldScans = new HoldScanSettings
        {
            Enabled = bool.TryParse(
                section["HoldScans:Enabled"] ?? Environment.GetEnvironmentVariable("HOLDSCANS__ENABLED"),
                out var holdScans) && holdScans,
            MaxBytesPerUser = ParseBytes(section["HoldScans:MaxBytesPerUser"], "HOLDSCANS__MAXBYTESPERUSER", scanDefaults.MaxBytesPerUser),
            MaxTotalBytes = ParseBytes(section["HoldScans:MaxTotalBytes"], "HOLDSCANS__MAXTOTALBYTES", scanDefaults.MaxTotalBytes),
            MinFreeDiskBytes = ParseBytes(section["HoldScans:MinFreeDiskBytes"], "HOLDSCANS__MINFREEDISKBYTES", scanDefaults.MinFreeDiskBytes),
        };

        Training = new TrainingSettings
        {
            OpenToEverybody = TrainingSettings.ParseOpenToEverybody(
                section["Training:OpenToEverybody"] ?? Environment.GetEnvironmentVariable("TRAINING__OPENTOEVERYBODY")),
            QuotaBytes = ParseBytes(section["Training:QuotaBytes"], "TRAINING__QUOTABYTES", 2L * 1024 * 1024 * 1024),
            TotalQuotaBytes = TrainingSettings.ParseTotalQuota(
                section["Training:TotalQuotaBytes"] ?? Environment.GetEnvironmentVariable(TrainingSettings.TotalQuotaVariable)),
            GuestTotalQuotaBytes = TrainingSettings.ParseGuestTotalQuota(
                section["Training:GuestTotalQuotaBytes"] ?? Environment.GetEnvironmentVariable(TrainingSettings.GuestTotalQuotaVariable)),
            GuestsMayUpload = PublicWallsSettings.AddressIsBelievable(PublicWalls.AllowUntrustedProxy, Server.TrustedProxies),
            MaxProjectsPerUser = (int)ParseBytes(section["Training:MaxProjectsPerUser"], "TRAINING__MAXPROJECTSPERUSER", 100),
            MaxUploadBytes = ParseBytes(section["Training:MaxUploadBytes"], "TRAINING__MAXUPLOADBYTES", 40L * 1024 * 1024),
            ParallelIntakes = Math.Max(1, (int)ParseBytes(section["Training:ParallelIntakes"], "TRAINING__PARALLELINTAKES", 2)),
            ExportMinSharpness = ParseBytes(section["Training:ExportMinSharpness"], "TRAINING__EXPORTMINSHARPNESS", 20),
        };

        WallImage = new WallImageSettings
        {
            StoragePath = section["WallImage:StoragePath"]
                          ?? Environment.GetEnvironmentVariable("WALLIMAGE__STORAGEPATH")
                          ?? "wall-images",
        };

        Smtp = new SmtpSettings
        {
            Host = section["Smtp:Host"] ?? Environment.GetEnvironmentVariable("SMTP__HOST"),
            Port = int.TryParse(
                section["Smtp:Port"] ?? Environment.GetEnvironmentVariable("SMTP__PORT"),
                out var smtpPort)
                ? smtpPort
                : 587,
            Username = section["Smtp:Username"] ?? Environment.GetEnvironmentVariable("SMTP__USERNAME"),
            Password = section["Smtp:Password"] ?? Environment.GetEnvironmentVariable("SMTP__PASSWORD"),
            From = section["Smtp:From"] ?? Environment.GetEnvironmentVariable("SMTP__FROM"),
            FromName = section["Smtp:FromName"] ?? Environment.GetEnvironmentVariable("SMTP__FROMNAME") ?? "Blocwerk",
            Security = ParseSmtpSecurity(
                section["Smtp:Security"] ?? Environment.GetEnvironmentVariable("SMTP__SECURITY")),
        };

        GymRequestEmail = section["Gyms:RequestEmail"] ?? Environment.GetEnvironmentVariable("GYMS__REQUESTEMAIL") ?? BlocwerkContact.Email;

        // A textures job over 200 full-size photos runs well past the old 30 min (wall-geometry: TEXTURES_TIMEOUT_S 45 min).
        GeometryService = ComputeServiceSettings.Bind(section, "GeometryService", "GEOMETRYSERVICE", TimeSpan.FromMinutes(60));
        GeometryTextures = GeometryTextureSettings.Bind(section);
        SplatService = ComputeServiceSettings.Bind(section, "SplatService", "SPLATSERVICE", TimeSpan.FromHours(4));
        SplatMaxSteps = int.TryParse(
            section["SplatService:MaxSteps"] ?? Environment.GetEnvironmentVariable("SPLATSERVICE__MAXSTEPS"),
            out var splatSteps) && splatSteps > 0
            ? splatSteps
            : null;

        Auth = AuthSettings.Bind(section);

        GitHubOAuth = BindOAuthProvider(section, "GitHub", "https://github.com/login/oauth/authorize");
        GoogleOAuth = BindOAuthProvider(section, "Google", "https://accounts.google.com/o/oauth2/v2/auth");
        MicrosoftOAuth = BindOAuthProvider(section, "Microsoft", "https://login.microsoftonline.com/consumers/oauth2/v2.0/authorize");

        var admins = section.GetSection("AdminIdentifiers").Get<List<string>>();
        if (admins is not null)
        {
            AdminIdentifiers = admins;
        }
    }

    private static OAuthProviderSettings BindOAuthProvider(IConfigurationSection section, string name, string defaultUrl)
    {
        var prefix = $"{name}OAuth";
        var envPrefix = name.ToUpperInvariant();

        return new OAuthProviderSettings
        {
            Enabled = bool.TryParse(
                section[$"{prefix}:Enabled"] ?? Environment.GetEnvironmentVariable($"{envPrefix}__ENABLED"),
                out var enabled) && enabled,
            ClientId = section[$"{prefix}:ClientId"]
                       ?? Environment.GetEnvironmentVariable($"{envPrefix}__CLIENTID")
                       ?? string.Empty,
            ClientSecret = section[$"{prefix}:ClientSecret"]
                           ?? Environment.GetEnvironmentVariable($"{envPrefix}__CLIENTSECRET")
                           ?? string.Empty,
            OAuthUrl = section[$"{prefix}:OAuthUrl"]
                       ?? Environment.GetEnvironmentVariable($"{envPrefix}__OAUTHURL")
                       ?? defaultUrl,
        };
    }

    private static string GenerateRandomKey()
    {
        var bytes = new byte[32];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToHexStringLower(bytes);
    }

    private static SmtpSecurity ParseSmtpSecurity(string? value) =>
        Enum.TryParse<SmtpSecurity>(value, ignoreCase: true, out var security)
            ? security
            : SmtpSecurity.StartTls;

    private static long ParseBytes(string? sectionValue, string envName, long fallback) =>
        long.TryParse(sectionValue ?? Environment.GetEnvironmentVariable(envName), out var value) && value > 0
            ? value
            : fallback;
}

public class OAuthProviderSettings
{
    public bool Enabled { get; set; }

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public string OAuthUrl { get; set; } = string.Empty;
}

public class ServerSettings
{
    public string Url { get; set; } = "https://localhost:5001";

    public int Port { get; set; } = 5001;

    /// <summary>
    /// Reverse proxies whose <c>X-Forwarded-*</c> headers are believed: IP addresses or CIDR networks
    /// (<c>Blocwerk:Server:TrustedProxies</c>, env <c>BLOCWERK__SERVER__TRUSTEDPROXIES__0</c> or the
    /// comma-separated <c>SERVER__TRUSTEDPROXIES</c>). Empty keeps the historical behaviour: every
    /// sender is trusted, so the client IP (rate limits, logs) is only as honest as the last
    /// forwarded entry.
    /// </summary>
    public IReadOnlyList<string> TrustedProxies { get; set; } = [];

    public string JwtIssuer => Url;
}

public class PostgresSettings
{
    public const int DefaultMaxPoolSize = 60;

    public const int DefaultIdleLifetimeSeconds = 30;

    public string Host { get; set; } = "localhost";

    public int Port { get; set; } = 5051;

    public string Database { get; set; } = "blocwerk";

    public string Username { get; set; } = "postgres";

    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// The most connections the app opens at once; env <c>POSTGRES__MAXPOOLSIZE</c>. Postgres allows 100 by default, and
    /// backups, psql and a second app during a deploy need some of them. Whoever finds all of them busy waits.
    /// </summary>
    public int MaxPoolSize { get; set; } = DefaultMaxPoolSize;

    /// <summary>
    /// Seconds an unused connection stays open; env <c>POSTGRES__IDLELIFETIMESECONDS</c>. Short, because one change
    /// reloads every open page at once and the connections of that moment are not needed afterwards.
    /// </summary>
    public int IdleLifetimeSeconds { get; set; } = DefaultIdleLifetimeSeconds;

    /// <summary>The pool's limits come first: in a connection string the last value of an option counts.</summary>
    public string ConnectionString =>
        $"Maximum Pool Size={MaxPoolSize};Connection Idle Lifetime={IdleLifetimeSeconds};" +
        $"Host={Host};Port={Port};Database={Database};Username={Username};Password={Password};SSL Mode=Prefer";
}

/// <summary>
/// Beta clip storage and normalization. Clips are stored on disk (not the database) so large
/// uploads are possible. Every upload is stored verbatim first, then the background normalizer
/// re-encodes it to a universally playable H.264/AAC MP4 (already-web-safe clips are only remuxed).
/// </summary>
public class BetaVideoSettings
{
    public string StoragePath { get; set; } = "beta-videos";

    /// <summary>
    /// Target video bitrate (bits/s) for a full re-encode. ~3 Mbps keeps a typical short clip to a
    /// few MB while staying visually clean at the 720p cap; env <c>BETAVIDEO__TARGETVIDEOBITSPERSECOND</c>.
    /// The encoder caps the peak at 1.5x this, so file size scales with clip length, not the source.
    /// </summary>
    public long TargetVideoBitsPerSecond { get; set; } = 3_000_000;

    /// <summary>Hard upload ceiling; env <c>BETAVIDEO__MAXUPLOADBYTES</c>. The original is stored, then normalized.</summary>
    public long MaxUploadBytes { get; set; } = 4L * 1024 * 1024 * 1024;

    /// <summary>
    /// How many bytes of clips one user may upload within <see cref="QuotaWindowDays"/>; env <c>BETAVIDEO__QUOTABYTES</c>.
    /// Default 10 GB. 0 or negative disables the quota.
    /// </summary>
    public long QuotaBytes { get; set; } = 10L * 1024 * 1024 * 1024;

    /// <summary>The rolling window of <see cref="QuotaBytes"/>, in days; env <c>BETAVIDEO__QUOTAWINDOWDAYS</c>. Default 30.</summary>
    public int QuotaWindowDays { get; set; } = 30;

    /// <summary>
    /// Hard per-ffmpeg-invocation ceiling (seconds); env <c>BETAVIDEO__MAXENCODESECONDS</c>. A clip that
    /// makes ffmpeg hang would otherwise block the single normalizer worker forever (a poison pill that
    /// survives reboot via the stale-Processing reset). On timeout the process is killed and the clip is
    /// marked Failed. 0 or negative disables the cap (not recommended). Default 10 minutes.
    /// </summary>
    public int MaxEncodeSeconds { get; set; } = 600;

    /// <summary>The <see cref="MaxEncodeSeconds"/> ceiling as a <see cref="TimeSpan"/>; infinite when disabled.</summary>
    public TimeSpan EncodeTimeout =>
        MaxEncodeSeconds > 0 ? TimeSpan.FromSeconds(MaxEncodeSeconds) : Timeout.InfiniteTimeSpan;

    public string FfmpegPath { get; set; } = "ffmpeg";

    public string FfprobePath { get; set; } = "ffprobe";

    /// <summary>
    /// HLS segment length (seconds); env <c>BETAVIDEO__HLSSEGMENTSECONDS</c>. Also drives the encoder's
    /// keyframe interval so every segment starts on an IDR frame (seamless bitrate switching). Default 4.
    /// </summary>
    public int HlsSegmentSeconds { get; set; } = 4;

    /// <summary>
    /// The HLS adaptive-bitrate ladder (highest last). The transcoder includes only rungs whose height is
    /// at or below the source (never upscales) and always keeps the smallest. Env <c>BETAVIDEO__HLSLADDER</c>
    /// overrides it as a comma-separated <c>height:videoKbps:audioKbps</c> list, e.g.
    /// <c>360:800:96,480:1400:128,720:3000:128,1080:6000:192</c>.
    /// </summary>
    public IReadOnlyList<HlsRung> HlsLadder { get; set; } = DefaultLadder;

    private static readonly HlsRung[] DefaultLadder =
    [
        new(360, 800, 96),
        new(480, 1400, 128),
        new(720, 3000, 128),
        new(1080, 6000, 192),
    ];

    /// <summary>
    /// Parses a <c>height:videoKbps:audioKbps</c> comma-separated ladder, falling back to the default when
    /// the string is empty or nothing parses. Rungs are sorted ascending by height so the smallest is first.
    /// </summary>
    public static IReadOnlyList<HlsRung> ParseLadder(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DefaultLadder;
        }

        var rungs = new List<HlsRung>();
        foreach (var entry in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length == 3
                && int.TryParse(parts[0], out var h) && h > 0
                && int.TryParse(parts[1], out var v) && v > 0
                && int.TryParse(parts[2], out var a) && a > 0)
            {
                rungs.Add(new HlsRung(h, v, a));
            }
        }

        return rungs.Count > 0
            ? rungs.OrderBy(r => r.Height).ToArray()
            : DefaultLadder;
    }
}

/// <summary>
/// Wall image storage. Images pushed in by cameras or clients are stored on disk rather than the
/// database, the same way beta clips are (see <see cref="BetaVideoSettings"/>).
/// </summary>
public class WallImageSettings
{
    public string StoragePath { get; set; } = "wall-images";
}
