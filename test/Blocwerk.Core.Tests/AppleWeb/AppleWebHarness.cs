// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Authentication.Apple;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.DeviceLinks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AppleWeb;

/// <summary>
/// The web Sign in with Apple pieces wired to an isolated database and a stubbed Apple: the real cookie, ticket store,
/// token client, shared validator and link service, with Apple's token endpoint answering <see cref="NextIdToken"/>.
/// </summary>
internal sealed class AppleWebHarness : IDisposable
{
    public const string RedirectUri = "https://blocwerk.test/oauth-callback/apple";

    private readonly SqliteConnection connection;

    public AppleWebHarness(bool withKey = true)
    {
        var connectionString = TestDbContextFactory.IsolatedDatabase();
        connection = new SqliteConnection(connectionString);
        connection.Open();
        Db = new TestDbContextFactory(connectionString);
        using (var db = Db.CreateDbContext())
        {
            db.Database.EnsureCreated();
        }

        var settings = AppleWebTestKeys.Settings(withKey ? AppleWebTestKeys.NewKey().Pem : string.Empty);
        var secret = new AppleClientSecret(settings);
        var http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(AppleTokenClient.HttpClientName).Returns(_ => new HttpClient(new AnswerHandler(this)));
        var tokens = new AppleTokenClient(http, settings, secret, Log.For<AppleTokenClient>());
        var protector = new AppleGrantProtector(new EphemeralDataProtectionProvider());
        var validator = new AppleIdentityTokenValidator(Apple, new AppleSignInSettings(), NullLogger<AppleIdentityTokenValidator>.Instance);
        Links = new AppleSignInService(
            Db,
            validator,
            new AppleNonceStore(Db, new DataProtectionAppleNonceCodec(new EphemeralDataProtectionProvider())),
            Substitute.For<IApiKeyService>(),
            NullLogger<AppleSignInService>.Instance);
        Accounts = new AppleWebAccounts(Db, NullLogger<AppleWebAccounts>.Instance);
        Trust = new AppleWebTrust(Db, NullLogger<AppleWebTrust>.Instance);
        Kept = new AppleGrantStore(Db, protector, new AppleSignInSettings(), Log.For<AppleGrantStore>(), Clock);
        Withdrawal = new AppleGrantWithdrawal(Db, protector, tokens, Log.For<AppleGrantWithdrawal>(), Clock);
        AppCodes = new AppleAppCodes(tokens, validator, Kept, Log.For<AppleAppCodes>()) { Patience = TimeSpan.FromMilliseconds(500) };
        Web = new AppleWebSignIn(
            settings,
            secret,
            new AppleCallbackStore(),
            tokens,
            validator,
            new AppleSignInSettings { WebAudiences = [AppleWebTestKeys.ServicesId] },
            Accounts,
            Links,
            new AppleWebConfirmation(Trust, new AppleConfirmCookie(new EphemeralDataProtectionProvider())),
            Kept);
    }

    public FakeApple Apple { get; } = new();

    public TestDbContextFactory Db { get; }

    public AppleSignInService Links { get; }

    public AppleWebAccounts Accounts { get; }

    public AppleWebTrust Trust { get; }

    public AppleWebSignIn Web { get; }

    public AppleGrantStore Kept { get; }

    public AppleGrantWithdrawal Withdrawal { get; }

    /// <summary>The trade of the app's codes, which waits half a second for Apple.</summary>
    public AppleAppCodes AppCodes { get; }

    /// <summary>The time the kept tokens and their withdrawal go by.</summary>
    public MutableTestClock Clock { get; } = new(new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero));

    /// <summary>What the token client, the store and the withdrawal logged.</summary>
    public CapturedLog Log { get; } = new();

    /// <summary>The refresh token Apple sends with the next identity token; null: none.</summary>
    public string? NextRefreshToken { get; set; }

    /// <summary>The tokens Apple was asked to withdraw, each with the client that asked.</summary>
    public List<(string Token, string Client)> Withdrawn { get; } = [];

    /// <summary>What Apple's endpoint for withdrawing answers with; null: Apple cannot be reached.</summary>
    public HttpStatusCode? RevokeAnswer { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets or sets a value indicating whether Apple's token endpoint takes the code and then never answers.</summary>
    public bool NeverAnswers { get; set; }

    /// <summary>How many codes Apple's token endpoint was given.</summary>
    public int CodesTraded { get; private set; }

    /// <summary>What Apple's token endpoint answers with next; null makes it refuse the code.</summary>
    public string? NextIdToken { get; set; }

    /// <summary>
    /// One whole round trip up to the verified <c>sub</c>: the authorize parameters for a fresh raw nonce, Apple's form
    /// POST carrying <paramref name="userField"/>, the callback taking the code for its state, and the exchange
    /// returning a token Apple signed for <paramref name="subject"/> and <paramref name="audience"/>.
    /// </summary>
    public async Task<(string? Subject, AppleCallbackTicket Ticket)> RoundTripAsync(
        string subject,
        string? userField = null,
        string audience = AppleWebTestKeys.ServicesId,
        string? email = null)
    {
        var state = Guid.NewGuid().ToString();
        var code = $"code-{Guid.NewGuid():N}";
        var rawNonce = AppleWebSignIn.NewRawNonce();
        var parameters = AppleWebSignIn.AuthorizeParameters(rawNonce);
        Assert.True(Web.AcceptCallback(state, code, userField));

        NextIdToken = Apple.IdToken(subject, parameters["nonce"], audience, email);
        Assert.True(Web.TryTakeTicket(code, state, out var ticket));
        return ((await Web.VerifyAsync(code, rawNonce, RedirectUri))?.Subject, ticket);
    }

    /// <summary>An account with a password, so its Apple ID is not its only way in.</summary>
    public async Task<User> AddUserAsync(string name)
    {
        var user = new User { Identifier = $"local__{name}", DisplayName = name, PasswordHash = "hash" };
        await using var db = Db.CreateDbContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public void Dispose() => connection.Dispose();

    private sealed class AnswerHandler(AppleWebHarness harness) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/auth/revoke")
            {
                var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
                harness.Withdrawn.Add((form["token"].ToString(), form["client_id"].ToString()));
                return new HttpResponseMessage(harness.RevokeAnswer ?? throw new HttpRequestException("Apple is away"));
            }

            harness.CodesTraded++;
            if (harness.NeverAnswers)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            var refresh = harness.NextRefreshToken is { } kept ? $",\"refresh_token\":\"{kept}\"" : string.Empty;
            return harness.NextIdToken is { } token
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{{\"id_token\":\"{token}\"{refresh}}}") }
                : new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("""{"error":"invalid_grant"}""") };
        }
    }
}
