using Blocwerk.Core.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Kiosk;

/// <summary>
/// What a kiosk session may reach, regardless of the acting user's authority over the wall.
/// </summary>
/// <remarks>
/// This is a second axis, not a cap on the first. The acting user keeps FULL authority over the wall
/// and its boulders — including destructive wall-admin actions — because that is a locked product
/// decision. What is blocked here is everything whose blast radius escapes the tablet and the
/// session: taking over the account (password, second factor, e-mail, linking another login),
/// minting a credential or a membership that outlives the 30 minutes, creating accounts or walls,
/// and app-wide administration, which is not wall authority at all.
/// <para>
/// <b>This is an ALLOW-list, deliberately.</b> It started as a deny-list and that shape was wrong for
/// a device bolted to a public wall: every page added to the app afterwards is reachable from the
/// tablet until somebody remembers to add it here, and the list only ever grows. Inverted, the
/// default for anything new is "not from the tablet", and the cost of forgetting is a page that has
/// to be allowed rather than a hole that has to be found. <see cref="AllowedPageTypes"/> is kept
/// honest by a test that fails when ANY routable page in Blocwerk.Web is neither allowed nor
/// explicitly refused, so adding a page forces the decision rather than defaulting either way.
/// </para>
/// <para>
/// <see cref="DeniedPaths"/> is still needed alongside it, for the dangerous routes that sit UNDER an
/// allowed prefix — <c>/walls/create</c> under <c>/walls</c>. It is consulted first and wins.
/// </para>
/// <para>
/// Three enforcement points share this list, because no single one covers everything:
/// <see cref="Middleware.KioskRestrictionMiddleware"/> for anything that arrives as an HTTP request,
/// <see cref="Authorization.KioskRouteHandler"/> for in-circuit Blazor navigation (which never
/// touches middleware), and the service guards in <c>KioskGuardedApiKeyService</c>,
/// <c>CurrentUserService</c>, <c>KioskService</c>, <c>PasswordLoginService</c>, <c>WallService</c>
/// and <c>WallAdminGuard</c> for mutations invoked directly from inside a circuit. The service
/// guards are the real gate; the two route gates keep users out of pages that would only fail later.
/// </para>
/// </remarks>
public static class KioskRestrictions
{
    /// <summary>
    /// Paths refused outright, even when they sit under something in
    /// <see cref="AllowedPathPrefixes"/>. Matched by path SEGMENT prefix, so
    /// <c>/settings/api-keys/anything</c> is covered and <c>/settings/api-keys-ish</c> is not.
    /// </summary>
    public static readonly IReadOnlyList<string> DeniedPaths =
    [
        // /profile is deliberately NOT here, and was. That path serves TWO things: the acting user's
        // own settings and — on /profile/{userId} — another member's PUBLIC profile, which is what a
        // name on the leaderboard or a setter's byline links to. Denying the path denied both, so
        // every such tap on the tablet bounced to ?kiosk_blocked=1, and it also took the zoom-lens
        // preference, the progression window and the whole TopLogger surface with it. None of those
        // are account security. The account-security half is refused where it actually happens: the
        // password and second factor at CurrentUserService.EnsureNotKiosk, the e-mail inline at the
        // write in Profile.razor, and the API-key mint at KioskGuardedApiKeyService — and the widgets
        // for all of them are hidden on the page for a kiosk session, as defence in depth.

        // Attaching another OAuth identity to the acting user's account: a permanent takeover that
        // would outlive the session by years. /account/link starts the flow and /account/external
        // carries it to the provider, so both are refused.
        //
        // /account/callback is deliberately NOT here. That one route serves TWO flows — it branches
        // into link/merge only when the link-intent cookie is present, and is otherwise the ordinary
        // OAuth sign-in completion. Refusing the path refused both, which made every allowed sign-in
        // surface (/oauth-select, /signing-in, /account/login, /oauth-callback) a dead end and left a
        // wall admin unable to sign in at the tablet at all. The link/merge half is refused inside
        // the branch instead, in AccountController.HandleLinkCallbackAsync.
        "/account/link",
        "/account/external",

        // The official instance's landing pages (/about itself, the legal page, stays open to a tablet).
        "/landing",
        "/about/features",
        "/about/docs",
        "/gym-owners",
        "/roadmap",

        // Setting a password from the tablet, by either route: the guarded one and the reset one.
        "/account/password",
        "/forgot-password",
        "/reset-password",

        // Creating an ACCOUNT from the tablet. Paired with a share link generated in the same
        // session, this is how a stranger turns thirty minutes of borrowed authority into permanent
        // membership; the share link is refused at the service too.
        "/signup",

        // Redeeming a share link — the other half of that pair.
        "/join",

        // Creating a wall the tablet is not, and can never be, registered to.
        "/walls/create",

        // API-key minting pages.
        "/settings/api-keys",

        // Erasing the account. A tablet acts AS a consenting member for thirty minutes; wiping that
        // member's identity across every wall they belong to is permanent and is the exact shape of
        // "blast radius escapes the tablet" this list exists for. Refused at the service too
        // (AccountDeletionService.DeleteAsync), which is the real gate.
        "/settings/delete-account",

        // App-wide administration. Note this is NOT wall authority — a kiosk session keeps all of
        // that — it is authority over every wall and every user in the installation.
        "/administration",

        // Wall Training is a person's own photos and a rights statement in their name: never from a tablet. Its pages are
        // refused by not being allowed; its routes sit under the allowed /api prefix, so they are refused here.
        "/api/wall-training",

        // Approving a device pairing, which mints a kiosk key: a credential that outlives the
        // session. /kiosk is an allowed PREFIX, so without this entry the middleware waves the page
        // through and the route gate is the only thing refusing it. Both refuse it now — the gate
        // covers in-circuit navigation, which never touches middleware, and this covers the first
        // HTTP GET before any circuit exists.
        "/kiosk/approve",
    ];

    /// <summary>
    /// Everything a kiosk tablet legitimately needs, by path SEGMENT prefix. Anything not under one
    /// of these (and not the site root) is refused.
    /// </summary>
    public static readonly IReadOnlyList<string> AllowedPathPrefixes =
    [
        // The wall, its boulders, and the wall list — which a kiosk sees narrowed to its own wall
        // anyway, by the query filter. /walls/create is carved back out above.
        "/walls",

        // The installed app's start, which only redirects to the wall list.
        "/open",

        // The kiosk's own endpoints: registering the tablet, picking a member, releasing, and the
        // member picker page.
        "/kiosk",

        // The acting user's own climbing record and training logs: reads and writes that never
        // leave their account, which is exactly what the tablet is for.
        "/activity",
        "/home",
        "/training",

        // Profiles: the acting user's own, and — the point of allowing it — another member's public
        // profile behind a name on the members list or the leaderboard. The account-security widgets
        // are hidden here for a kiosk session and refused at the service beneath them either way.
        "/profile",

        // Calculators and guides. No account surface at all, and genuinely useful at the wall.
        "/tools",
        "/guides",

        // Static content pages. /whats-new is the release notes the version in the Info popover links
        // to; the popover shows on a tablet too, next to About and Privacy.
        "/about",
        "/privacy",
        "/whats-new",

        // The community rules and the contact page: static text, linked from the same popover.
        "/terms",
        "/support",

        // Where the cookie handler lands a forbidden signed-in user. Static text and a link home;
        // kiosk refusals are answered by the middleware and never come here.
        "/access-denied",

        // The keyboard-shortcut reference. Needed as a PREFIX, not just as an allowed page type:
        // the `?` key opens /help/keyboard in a NEW TAB, which is a fresh HTTP GET that hits the
        // middleware and never the in-circuit route gate. Without this the page entry below would
        // be inert for the only way anyone actually reaches the page.
        "/help",

        // Signing in and out on the tablet. The sign-in surface must stay reachable: kiosk
        // registration itself posts from /oauth-select, and its failure redirect lands back there.
        // The account-TAKEOVER halves of this surface (/account/link, /account/external,
        // /account/password) are refused above.
        "/oauth-select",
        "/oauth-callback",
        "/signing-in",
        "/account/login",

        // Where an OAuth sign-in actually completes. Allowed because refusing it refuses ordinary
        // sign-in too; its link/merge branch refuses itself for a kiosk session.
        "/account/callback",
        "/account/logout",
        "/account/totp",
        "/authorize",

        // The REST and media surfaces. These carry their own authorisation, and the wall query
        // filter pins the wall-scoped ones to the kiosk's wall; the offline replay controllers under
        // /api/offline are what the tablet uses to flush a queue after a network drop.
        "/api",
        "/media",

        // The offline client (Phase 3, PR 3.15): one shell and its files, the same bytes for every path and identity,
        // with no data in them. The worker precaches it from /v/ and hands a failed gym navigation to it; on a tablet
        // it then reads only the bound wall's kiosk-class cache, never marks (client-store.js). Refused, the tablet's
        // precache failed and an outage showed offline.html.
        "/v",

        // Blazor's own plumbing: the circuit hub, the runtime, and Razor class library assets.
        "/_blazor",
        "/_framework",
        "/_content",

        // Static assets from wwwroot, plus the operational endpoints that never carry identity.
        "/css",
        "/js",
        "/fonts",
        "/icons",
        "/img",

        // Vendored libraries under wwwroot/lib: three.js and spark for the 3D view (an allowed kiosk
        // page), hls.js for beta clips. Without this every module import there is a 302.
        "/lib",
        "/manifest.webmanifest",
        "/robots.txt",
        "/offline.html",
        "/favicon.ico",
        "/health",
        "/metrics",

        // The liveness beacon the "server is updating" overlay polls. It works today only because
        // maintenance.js sends `credentials: 'omit'`, which makes the request arrive with no kiosk
        // cookie for the middleware to judge — a coincidence, not a design. The moment anyone
        // changes that to 'same-origin' the omission turns every poll on every tablet into a 302 to
        // a full wall-page render, every two seconds, and `.json()` then throws on the HTML so the
        // tablets never reload at all. Listed here so the beacon is allowed on its own merits: it
        // carries no identity, reads no database and answers the same bytes to everyone.
        "/alive",
    ];

    /// <summary>
    /// Blazor page component type names a kiosk session may route to in-circuit. Matched by full
    /// type name because this project cannot reference Blocwerk.Web (the dependency runs the other
    /// way); <c>KioskAuthTests</c> has the test that keeps the two in step.
    /// </summary>
    public static readonly IReadOnlyList<string> AllowedPageTypes =
    [
        "Blocwerk.Web.Components.Pages.Home",
        "Blocwerk.Web.Components.Pages.About",
        "Blocwerk.Web.Components.Pages.Privacy",
        "Blocwerk.Web.Components.Pages.Terms",
        "Blocwerk.Web.Components.Pages.Support",

        // The release notes behind the version in the Info popover. Same footing as About and Privacy:
        // static SSR, [AllowAnonymous], read-only, nothing to hand out. The notes come from GitHub
        // through the server (cached, sanitised); their links open GitHub in a new tab and carry
        // nothing of the session, so the blast radius stays on the tablet.
        "Blocwerk.Web.Components.Pages.WhatsNew",
        "Blocwerk.Web.Components.Pages.AccessDenied",
        "Blocwerk.Web.Components.Pages.Activity",
        "Blocwerk.Web.Components.Pages.ActivityView",
        "Blocwerk.Web.Components.Pages.HomeWall",
        "Blocwerk.Web.Components.Pages.OAuthSelect",
        "Blocwerk.Web.Components.Pages.SigningIn",
        "Blocwerk.Web.Components.Pages.TotpChallenge",
        "Blocwerk.Web.Components.Pages.Guides.Guides",
        "Blocwerk.Web.Components.Pages.Guides.AngleWedge",
        "Blocwerk.Web.Components.Pages.Guides.HomewallsVolumes",

        // The keyboard-shortcut reference at /help/keyboard. Allowed on the same footing as About,
        // Privacy and the guides: static SSR content, [AllowAnonymous], no data access, no actions,
        // nothing to hand out. Refusing it would be a new policy, not this list's policy — nothing
        // is refused here for being merely unhelpful on a tablet, only for a blast radius that
        // escapes the session, and documentation of key bindings has none.
        //
        // The new-tab worry cuts the other way. A wall that has opted in via
        // Wall.AllowKioskKeyboardShortcuts is a wall whose admin WANTS a keyboard at the tablet, and
        // `?` is the one binding that tells a user what the other keys do; refusing it turns that
        // key into a bounce to ?kiosk_blocked=1 — the same "looks like the tablet is broken" failure
        // that put Profile and KioskPair on this list. The tab it opens carries a "← Home" link and
        // the page is otherwise a dead end by construction, so the worst case is a second tab
        // showing static text. On a wall that has NOT opted in the key never fires at all.
        "Blocwerk.Web.Components.Pages.Help.KeyboardShortcuts",
        "Blocwerk.Web.Components.Pages.Kiosk.KioskUsers",

        // Profiles — one page serving /profile and /profile/{userId}. Allowed for the SECOND route:
        // refusing the page refused every tap on a member's name, which made the tablet look broken.
        // The page type cannot be routed on, so the own-settings half is handled inside the page: it
        // hides the e-mail, password, second-factor, linked-account and API-key widgets for a kiosk
        // session. That hiding is cosmetic — the gates are CurrentUserService.EnsureNotKiosk, the
        // inline check at the e-mail write, KioskGuardedApiKeyService, and /settings/api-keys and
        // /account/link still sitting on DeniedPaths above.
        "Blocwerk.Web.Components.Pages.Profile",

        // The pairing page a tablet shows before it is anything. Allowed for a reason that only
        // shows up AFTER pairing succeeds: the device is a kiosk from that moment on, so a refresh,
        // a back button, or somebody re-pairing the tablet to a different wall would land a kiosk
        // session here — and if this were refused, that would 302 to ?kiosk_blocked=1 and look like
        // the tablet had broken. It is also the right answer on the merits: the page hands out
        // nothing, and re-pairing a tablet in the gym is exactly the kind of thing somebody standing
        // at the tablet should be able to do, since physical access already unregisters it.
        "Blocwerk.Web.Components.Pages.Kiosk.KioskPair",
        "Blocwerk.Web.Components.Pages.Training.Hangboard",
        "Blocwerk.Web.Components.Pages.Training.Pullups",
        "Blocwerk.Web.Components.Pages.Walls.WallList",
        "Blocwerk.Web.Components.Pages.Walls.WallDetail",
        "Blocwerk.Web.Components.Pages.Walls.Wall3D",
        "Blocwerk.Web.Components.Pages.Walls.BoulderCreate",
        "Blocwerk.Web.Components.Pages.Walls.BoulderDetail",
        "Blocwerk.Web.Components.Pages.Walls.BoulderRevise",
        "Blocwerk.Web.Components.Pages.Walls.BoulderVariantsPage",

        // The wall's hold inventory, linked from the settings page the tablet already shows. Read-only and the same
        // data the boulder page shows (products, approved pictures and buy links, which open in a new tab and carry
        // nothing of the session); nothing on it outlives the session. Refusing it would make the settings link bounce
        // to ?kiosk_blocked=1, the "the tablet looks broken" failure this list avoids.
        "Blocwerk.Web.Components.Pages.Walls.WallHoldInventory",
    ];

    /// <summary>
    /// Routable pages a kiosk session is explicitly refused. Everything routable that is on neither
    /// this list nor <see cref="AllowedPageTypes"/> is ALSO refused — this list exists so the test
    /// that enumerates Blocwerk.Web's pages can tell "decided: no" from "nobody has looked at it
    /// yet", and so the reason for each refusal has somewhere to live.
    /// </summary>
    public static readonly IReadOnlyList<string> RefusedPageTypes =
    [
        // The official instance's landing pages are for visitors; a tablet's Home is its wall.
        "Blocwerk.Web.Components.Pages.Landing.LandingHome",
        "Blocwerk.Web.Components.Pages.Landing.LandingFeatures",
        "Blocwerk.Web.Components.Pages.Landing.LandingDocs",
        "Blocwerk.Web.Components.Pages.Landing.LandingGymOwners",
        "Blocwerk.Web.Components.Pages.Landing.LandingRoadmap",

        // What waits for one person; a tablet answers for nobody.
        "Blocwerk.Web.Components.Pages.Attention.AttentionPage",
        "Blocwerk.Web.Components.Pages.Attention.AttentionWallRequestPage",

        // Credentials that outlive the session.
        "Blocwerk.Web.Components.Pages.Settings.ApiKeys",

        // Linking a phone mints a device key for the acting member: a credential that outlives the session.
        "Blocwerk.Web.Components.Pages.DeviceLink",

        // The live session is the climber's own, on their own device; a shared tablet never shows one.
        "Blocwerk.Web.Components.Pages.Sessions.SessionPage",

        // Choosing one's own home wall: a tablet's Home is always the wall it is registered to.
        "Blocwerk.Web.Components.Pages.ChooseHome",

        // Adding a past session to the climber's own history: for their own device too, like the live one.
        "Blocwerk.Web.Components.Pages.Sessions.PastSessionPage",
        "Blocwerk.Web.Components.Pages.Sessions.PastLoggingPage",

        // Gyms: a tablet belongs to one wall. Finding, adding and logging in a gym is done on a person's own device, and
        // /gyms is under no allowed prefix either.
        "Blocwerk.Web.Components.Pages.Gyms.GymList",
        "Blocwerk.Web.Components.Pages.Gyms.GymCreate",
        "Blocwerk.Web.Components.Pages.Gyms.GymSuggest",
        "Blocwerk.Web.Components.Pages.Gyms.GymPage",
        "Blocwerk.Web.Components.Pages.Gyms.GymPlanPage",
        "Blocwerk.Web.Components.Pages.Gyms.GymManageSections",
        "Blocwerk.Web.Components.Pages.Gyms.GymMapBuilder",
        "Blocwerk.Web.Components.Pages.Gyms.GymSettings",
        "Blocwerk.Web.Components.Pages.Gyms.GymReports",
        "Blocwerk.Web.Components.Pages.Gyms.SectionPage",
        "Blocwerk.Web.Components.Pages.Gyms.SectionBoulderPage",
        "Blocwerk.Web.Components.Pages.Gyms.SectionBoulderAdd",
        "Blocwerk.Web.Components.Pages.Gyms.SectionBoulderEdit",
        "Blocwerk.Web.Components.Pages.Gyms.GymInvitationPage",
        "Blocwerk.Web.Components.Pages.Public.PublicGymsPage",
        "Blocwerk.Web.Components.Pages.Public.PublicSectionPage",
        "Blocwerk.Web.Components.Pages.Public.PublicGymBoulderPage",

        // The static pages for a signed-out visitor of a public wall: a tablet reads its own wall through its own pages,
        // and is never sent to these (PublicWallRedirect leaves kiosk sessions alone).
        "Blocwerk.Web.Components.Pages.Public.PublicWallsPage",
        "Blocwerk.Web.Components.Pages.Public.PublicWallPage",
        "Blocwerk.Web.Components.Pages.Public.PublicBoulderPage",

        // Permanently erasing the acting member's account from a public tablet.
        "Blocwerk.Web.Components.Pages.Settings.DeleteAccount",

        // Confirming (or removing) an Apple ID linked in the app: a way into the account that outlives the session.
        "Blocwerk.Web.Components.Pages.AppleConfirm",
        "Blocwerk.Web.Components.Pages.SignInNotice",

        // The storage probe fills the device with up to 1.5 GB of test data and may crash the page: a
        // member's own-device diagnostic, not a tablet's. /storage-probe is under no allowed prefix either.
        "Blocwerk.Web.Components.Pages.Diagnostics.StorageProbe",

        // Authority over every wall in the installation.
        "Blocwerk.Web.Components.Pages.Administration.Dashboard",
        "Blocwerk.Web.Components.Pages.Administration.DbStats",
        "Blocwerk.Web.Components.Pages.Administration.DemoLookOverPage",
        "Blocwerk.Web.Components.Pages.Administration.EarlierPhotosAdmin",
        "Blocwerk.Web.Components.Pages.Administration.GymRequests",
        "Blocwerk.Web.Components.Pages.Administration.HoldProductsAdmin",
        "Blocwerk.Web.Components.Pages.Administration.Jobs",
        "Blocwerk.Web.Components.Pages.Administration.Reports",
        "Blocwerk.Web.Components.Pages.Administration.Runners",
        "Blocwerk.Web.Components.Pages.Administration.WallTrainingAdmin",

        // A person's own training photos, with a rights statement made in their name.
        "Blocwerk.Web.Components.Pages.WallTraining.WallTrainingList",
        "Blocwerk.Web.Components.Pages.WallTraining.WallTrainingProject",

        // Creating an account, and resetting the password of an existing one, from a public tablet.
        "Blocwerk.Web.Components.Pages.Signup",
        "Blocwerk.Web.Components.Pages.ForgotPassword",
        "Blocwerk.Web.Components.Pages.ResetPassword",

        // Permanent membership: minted on WallDetail, redeemed here. Both halves are refused, and
        // the minting is refused at the service as well.
        "Blocwerk.Web.Components.Pages.Join",

        // A one-time visitor link's landing page. A visit is for a guest's own phone; a tablet already shows its
        // wall, and using somebody's link from it would only burn the link. /visit is under no allowed prefix either.
        "Blocwerk.Web.Components.Pages.Visit",

        // A wall the tablet is not registered to, and cannot be.
        "Blocwerk.Web.Components.Pages.Walls.WallCreate",

        // The marker planner: an owner-desk task (drawing the wall, printing marker sheets) with
        // nothing for a tablet to do. /walls is an allowed PREFIX, so this entry is what refuses it in
        // circuit; saving is refused at MarkerPlanService too, which is the real gate.
        "Blocwerk.Web.Components.Pages.Walls.WallMarkerPlanner",

        // "Update panels + 3D": an admin uploading a visit's photos from their own device; WallRefreshService
        // refuses a kiosk too, which is the real gate.
        "Blocwerk.Web.Components.Pages.Walls.WallRefresh",

        // Confirming or dropping a wall's first 3D model: an admin's decision, from their own device; WallScanProcessService
        // refuses a kiosk too.
        "Blocwerk.Web.Components.Pages.Walls.WallModelCheck",

        // Adding a surface the scan left out changes the wall's 3D model, for its admins only.
        "Blocwerk.Web.Components.Pages.Walls.WallMissingPieces",

        // "Look over the wall": an admin or moderator answering what a panel update left open, which can remove a
        // hold or move boulders onto another one. From their own device; WallLookOverService refuses a kiosk too.
        "Blocwerk.Web.Components.Pages.Walls.WallLookOver",

        // Asking to join a public wall: a person on their own device, as themselves, never a shared tablet.
        "Blocwerk.Web.Components.Pages.Walls.RequestAccessPage",

        // The APPROVING half of device pairing. This page is for a wall admin on their own phone,
        // scanning the QR the tablet is showing; a tablet has no business on it. Approving mints a
        // kiosk key, which is precisely the "credential that outlives the session" this list exists
        // to keep off a public screen — and KioskGuardedApiKeyService refuses the mint from a kiosk
        // session anyway, so refusing the page here just makes it fail early and legibly instead of
        // after somebody has picked a wall. The page carries [Authorize] — without it the route gate
        // never evaluates and this entry would be inert — and /kiosk/approve is additionally on
        // DeniedPaths, so the middleware refuses the first GET too.
        "Blocwerk.Web.Components.Pages.Kiosk.KioskApprove",
    ];

    /// <summary>
    /// True when this session must be refused an account link/merge.
    /// </summary>
    /// <remarks>
    /// The link/merge branch of <c>/account/callback</c> calls this instead of the path being listed
    /// in <see cref="DeniedPaths"/>. The path cannot be denied: ORDINARY OAuth sign-in completes on
    /// the very same route, and denying it left a wall admin unable to sign in at a registered
    /// tablet at all. The branch is the only place the two flows are actually distinguishable.
    /// </remarks>
    public static bool IsBlockedAccountLink(IKioskContext? kioskContext)
    {
        return kioskContext is { IsKiosk: true };
    }

    /// <summary>True when a kiosk session must be refused this request path.</summary>
    public static bool IsBlockedPath(PathString path)
    {
        // The site root is the app's own landing page and every redirect's safe harbour. Matching it
        // as a prefix would allow everything, so it is an exact match instead.
        if (!path.HasValue || path.Value is "/" or "")
        {
            return false;
        }

        if (MatchesAny(path, DeniedPaths))
        {
            return true;
        }

        if (IsScopedCssBundle(path.Value))
        {
            return false;
        }

        return !MatchesAny(path, AllowedPathPrefixes);
    }

    /// <summary>True when a kiosk session must be refused this page component.</summary>
    /// <remarks>
    /// A null type is NOT a refusal: the route gates evaluate the default policy for HTTP endpoints
    /// too, where there is no page at all, and failing there would break every <c>[Authorize]</c>
    /// endpoint in the app.
    /// </remarks>
    public static bool IsBlockedPageType(Type? pageType)
    {
        if (pageType?.FullName is not { } name)
        {
            return false;
        }

        // Refusal is stated first even though absence from the allow-list would already refuse it.
        // The list was purely documentary before, which is how a page sat on it and stayed fully
        // reachable; reading it at runtime means an entry cannot be inert here either.
        if (RefusedPageTypes.Contains(name))
        {
            return true;
        }

        return !AllowedPageTypes.Contains(name);
    }

    private static bool MatchesAny(PathString path, IReadOnlyList<string> prefixes)
    {
        foreach (var prefix in prefixes)
        {
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The scoped-CSS bundle, <c>/Blocwerk.Web.styles.css</c> or its fingerprinted
    /// <c>/Blocwerk.Web.{hash}.styles.css</c>. It sits at the site root, so no segment prefix can
    /// allow it, and without it every page's <c>.razor.css</c> rules are missing on a tablet.
    /// </summary>
    private static bool IsScopedCssBundle(string path) =>
        path.IndexOf('/', 1) < 0
        && path.StartsWith("/Blocwerk.Web.", StringComparison.OrdinalIgnoreCase)
        && path.EndsWith(".styles.css", StringComparison.OrdinalIgnoreCase);
}
