// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// The harness's fixed world:
/// <list type="bullet">
/// <item><b>alpha</b>: Alice's wall with two panels, an active 3D model (texture, mask, splat), a boulder with a beta
/// video thumbnail (ticked and favourited by Alice and by Carol), a kiosk key, and Carol as a member who consented to the
/// kiosk (no PIN).</item>
/// <item>alpha also has a share link (<see cref="SeededWorld.ShareToken"/>).</item>
/// <item><b>beta</b>: Alice's second wall, one panel, and a boulder list long enough to scroll.</item>
/// <item><b>bobs</b>: Bob's wall, one panel. Bob is a member of nothing of Alice's.</item>
/// <item><b>social</b>: Erin's wall of comments and activity, with a kiosk key of its own and users of its own (Erin, Cora,
/// Dave), so no other test's walls or pages change with it (<see cref="SeedSocial"/>).</item>
/// <item><b>wide</b>: Pia's wall of two panels and a boulder with holds on both, with the new wall editor (<see cref="SeedMultiPanel"/>).</item>
/// <item><b>compare</b>: Noor's wall with a boulder to review after an update (<see cref="SeedCompare"/>).</item>
/// <item><b>moved</b>: Mona's wall with a boulder whose hold moved at an update, for its notice (<see cref="SeedMovedHold"/>).</item>
/// <item><b>grips</b>: Gina's wall of typed holds for the boulder browser's hold types (<see cref="SeedHoldTypes"/>).</item>
/// <item><b>landing</b>: Lena's wall with two favourites and three projects, for the browser's landing cards (<see cref="SeedLanding"/>).</item>
/// <item><b>members</b>: Rhea's wall with Max, Nia and Ola as members, for removing and leaving (<see cref="SeedMembers"/>).</item>
/// <item><b>model</b> and <b>modelTwo</b>: Theo's walls with a 3D model that renders, for the app's 3D view (<see cref="SeedView3D"/>).</item>
/// <item><b>visit</b>: Vic's wall with Mia as a member and an expired visitor link, for one-time visitor links (<see cref="SeedVisit"/>).</item>
/// <item><b>updateReady</b>: Quinn's wall with a prepared update to review (<see cref="SeedUpdateReady"/>).</item>
/// <item><b>scanRuns</b>, <b>scanModel</b>, <b>scanFailed</b>, <b>scanUpdateFailed</b> and <b>scanNotChecked</b>: Sina's new walls whose first 3D scan is on its way (<see cref="SeedScanLine"/>).</item>
/// <item><b>scanOnly-chromium</b> and <b>scanOnly-webkit</b>: Sina's walls that have only their first scan, one per browser (<see cref="SeedScanLine.AddOnlyScan"/>).</item>
/// <item><b>scanOwnHold</b>: the same with a hold added by hand (<see cref="SeedScanLine.AddScanWithOwnHold"/>).</item>
/// <item><b>scanLive-chromium</b> and <b>scanLive-webkit</b>: the same, live by itself with holds nobody has checked (<see cref="SeedScanLine.AddUncheckedScan"/>).</item>
/// <item><b>scanReview</b>: a new wall whose 3D model nobody confirmed and whose update waits in the review (<see cref="SeedScanLine.AddScanInReview"/>).</item>
/// <item><b>modelCheck-*</b>: Sina's walls whose scan's 3D model waits to be checked (<see cref="SeedModelCheck"/>): <b>confirm</b> and <b>drop</b> one per browser, <b>sure</b>, <b>angle</b>, <b>content</b>, <b>other</b> and <b>update</b> only to look at.</item>
/// <item><b>leftOut-*</b>: Sina's walls in use with a scan's 3D model: <b>chromium</b> and <b>webkit</b> get a left-out piece added, <b>none</b> has no such piece (<see cref="SeedModelCheck.AddInUse"/>).</item>
/// <item><b>updateReview</b>: an ordinary update with old and new photos that waits in the review (<see cref="SeedUpdateReview"/>).</item>
/// <item><b>outlines</b>: Ivo's wall with an update at the review of the recognised outlines (<see cref="SeedOutlineReview"/>).</item>
/// <item><b>undo</b>: Uma's wall after an update that can be undone (<see cref="SeedUndo"/>).</item>
/// <item><b>earlier</b>: Enya's wall after two updates, for removing its earlier photos (<see cref="SeedEarlierPhotos"/>).</item>
/// <item><b>foreign</b>: another one of Enya's like it, for the administrator who is no member.</item>
/// <item><b>look</b>: Lou's wall with a look-over open (<see cref="SeedLookOver"/>).</item>
/// <item><b>Tablet</b>: Kit's wall with members who have a PIN, for pairing a tablet (<see cref="SeedTabletPin"/>).</item>
/// <item><b>busy</b>: Pam's wall crowded with holds, for the wall editor's pull directions and for circuits (<see cref="SeedBusyWall"/>).</item>
/// <item><b>large</b>: Wes's wall of 800 holds, with the new wall editor (<see cref="SeedLargeWall"/>).</item>
/// <item><b>sharp</b>: Sid's wall with a sharp picture from a scan (<see cref="SeedSharpPicture"/>).</item>
/// <item><b>Runner shed</b>: Rudi's wall without photos, whose training failed on one of his 3D runners (<see cref="SeedRunners"/>).</item>
/// <item><b>lookers</b>: Oda's wall with Piet as a member and a share link, for those who only look (<see cref="SeedLookers"/>).</item>
/// </list>
/// Besides the walls there is Hugo's gym with its sections, where Finn climbs (<see cref="SeedGym"/>).
/// </summary>
internal sealed class SeedWalls
{
    private readonly BlocwerkDbContext db;
    private readonly FileSystemCaptureFileStore captures;
    private readonly BlocwerkSettings settings;

    public SeedWalls(BlocwerkDbContext db, BlocwerkSettings settings)
    {
        this.db = db;
        this.settings = settings;
        captures = new FileSystemCaptureFileStore(settings);
    }

    // Tara administers the installation and Tess labels training photos (wall-training.spec); neither has a wall.
    private (User Admin, User Trainer) SeedWallTraining()
    {
        var tara = AddUser("tara@browser.test", "Tara");
        tara.Role = IdentityRole.Admin;
        return (tara, AddUser("tess@browser.test", "Tess"));
    }

    public async Task<SeededWorld> SeedAsync()
    {
        var alice = AddUser("alice@browser.test", "Alice");
        var bob = AddUser("bob@browser.test", "Bob");
        var carol = AddUser("carol@browser.test", "Carol");
        var erin = AddUser("erin@browser.test", "Erin");
        var cora = AddUser("cora@browser.test", "Cora");
        var dave = AddUser("dave@browser.test", "Dave");

        // Links the companion app in device-link.spec.mjs and owns nothing else, so the keys it mints touch no other spec.
        var dina = AddUser("dina@browser.test", "Dina");

        // One for each engine: the spec switches it off.
        var hedda = AddUser("hedda@browser.test", "Hedda");
        var heidi = AddUser("heidi@browser.test", "Heidi");
        SeedHealth.Add(db, hedda);
        SeedHealth.Add(db, heidi);
        var tamsin = AddUser("tamsin@browser.test", "Tamsin");
        var tove = AddUser("tove@browser.test", "Tove");
        SeedHealth.AddUnticked(db, tamsin);
        SeedHealth.AddUnticked(db, tove);

        var alpha = AddWall("Alpha", alice, panels: 2, seed: 1);
        db.WallMembers.Add(new WallMember { WallId = alpha.Wall.Id, UserId = carol.Id, Role = WallRole.Member, KioskConsentedAt = DateTimeOffset.UtcNow });
        var geometry = await AddGeometryAsync(alpha.Wall.Id);
        var (thumbnail, boulderId) = AddVideoThumbnail(alpha.Wall.Id, alice.Id);
        AddMarks(boulderId, alice.Id, AttemptType.Send);
        AddMarks(boulderId, carol.Id, AttemptType.Flash);
        var kioskToken = AddKioskKey(alpha.Wall.Id, alice.Id);
        alpha.Wall.ShareToken = "browser-harness-share-token";

        var beta = AddWall("Beta", alice, panels: 1, seed: 10);
        AddListBoulders(beta.Wall.Id, alice.Id, 40);
        var stella = AddUser("stella@browser.test", "Stella");
        var styled = AddWall("Styled", stella, panels: 1, seed: 50);
        AddStyledBoulders(styled.Wall.Id, stella.Id);
        var bobs = AddWall("Bobs", bob, panels: 1, seed: 20);
        var socialWall = AddWall("Social", erin, panels: 1, seed: 30);
        var social = SeedSocial.Add(db, socialWall.Wall.Id, AddKioskKey(socialWall.Wall.Id, erin.Id), erin.Id, cora.Id, dave.Id);
        var pia = AddUser("pia@browser.test", "Pia");
        var wide = AddWall("Wide", pia, panels: 2, seed: 40);
        var widePanels = db.WallPanels.Local.Where(p => p.WallId == wide.Wall.Id).OrderBy(p => p.Col).Select(p => p.Id).ToList();
        var multiPanel = SeedMultiPanel.Add(db, wide.Wall.Id, widePanels, pia.Id);
        AddSpecBoulders(wide.Wall.Id, pia.Id);
        // Two photos of different shapes, the second one upright (boulder-page-goes-live.spec.mjs). One hold more on the wide one: the page opens there.
        var hana = AddUser("hana@browser.test", "Hana");
        var shapes = AddWall("Shapes", hana, panels: 2, seed: 170, lastHeight: 2560);
        var shapesPanels = db.WallPanels.Local.Where(p => p.WallId == shapes.Wall.Id).OrderBy(p => p.Col).Select(p => p.Id).ToList();
        var shapesBoulder = SeedMultiPanel.Add(db, shapes.Wall.Id, shapesPanels, hana.Id).Boulder;
        var oneMore = new Hold { WallId = shapes.Wall.Id, WallPanelId = shapesPanels[0], X = 0.25, Y = 0.7, Radius = 0.04 };
        db.Holds.Add(oneMore);
        db.BoulderHolds.Add(new BoulderHold { BoulderId = shapesBoulder, HoldId = oneMore.Id, Type = HoldType.Normal });
        var vera = AddUser("vera@browser.test", "Vera");
        var variants = AddWall("Variants", vera, panels: 1, seed: 60);
        SeedVariants.Add(db, variants.Wall.Id, db.WallPanels.Local.Single(p => p.WallId == variants.Wall.Id).Id, vera.Id);
        var noor = AddUser("noor@browser.test", "Noor");
        var compare = AddWall("Compare", noor, panels: 2, seed: 150);
        var compareBoulder = SeedCompare.Add(db, compare.Wall, db.WallPanels.Local.Where(p => p.WallId == compare.Wall.Id).ToList(), noor.Id);
        var gina = AddUser("gina@browser.test", "Gina");
        var grips = AddWall("Grips", gina, panels: 1, seed: 70);
        SeedHoldTypes.Add(db, grips.Wall.Id, db.WallPanels.Local.Single(p => p.WallId == grips.Wall.Id).Id, gina.Id);
        var lena = AddUser("lena@browser.test", "Lena");
        var landing = AddWall("Landing", lena, panels: 1, seed: 80);
        SeedLanding.Add(db, landing.Wall, lena.Id);
        var vic = AddUser("vic@browser.test", "Vic");
        var mia = AddUser("mia@browser.test", "Mia");
        var visit = AddWall("Visit", vic, panels: 1, seed: 90);
        var expiredVisitToken = SeedVisit.Add(db, visit.Wall.Id, vic.Id, mia.Id);
        var rhea = AddUser("rhea@browser.test", "Rhea");
        var max = AddUser("max@browser.test", "Max");
        var nia = AddUser("nia@browser.test", "Nia");
        var ola = AddUser("ola@browser.test", "Ola");
        var members = AddWall("Members", rhea, panels: 1, seed: 100);
        SeedMembers.Add(db, members.Wall, max.Id, nia.Id, ola.Id);
        // A wall its owner switches public and private again (visitor-pill.spec.mjs); private in the seed.
        var pella = AddUser("pella@browser.test", "Pella");
        var open = AddWall("Open", pella, panels: 1, seed: 200);
        AddListBoulders(open.Wall.Id, pella.Id, 3);
        var theo = AddUser("theo@browser.test", "Theo");
        var model = AddWall("Model", theo, panels: 1, seed: 110);
        var modelTwo = AddWall("Model two", theo, panels: 1, seed: 120);
        SeedView3D.AddGeometry(db, model.Wall.Id);
        SeedView3D.AddGeometry(db, modelTwo.Wall.Id);
        var uma = AddUser("uma@browser.test", "Uma");
        (uma.LoginUsername, uma.PasswordHash) = ("uma", new PasswordService().Hash(SeedSignIn.PasswordToChange));
        var undo = AddWall("Undo", uma, panels: 1, seed: 130);
        SeedUndo.Add(db, undo.Wall, db.WallPanels.Local.Single(p => p.WallId == undo.Wall.Id), uma.Id);
        var enya = AddUser("enya@browser.test", "Enya");
        var earlier = AddWall("Earlier photos", enya, panels: 2, seed: 135);
        var earlierBoulder = SeedEarlierPhotos.Add(db, earlier.Wall, db.WallPanels.Local.Where(p => p.WallId == earlier.Wall.Id).ToList(), enya.Id, seed: 137);
        var foreign = AddWall("Far away", enya, panels: 2, seed: 180);
        SeedEarlierPhotos.Add(db, foreign.Wall, db.WallPanels.Local.Where(p => p.WallId == foreign.Wall.Id).ToList(), enya.Id, seed: 182);
        var lou = AddUser("lou@browser.test", "Lou");
        var nils = AddUser("nils@browser.test", "Nils");
        var (nora, neva, nuno, nick) = (AddUser("nora@browser.test", "Nora"), AddUser("neva@browser.test", "Neva"), AddUser("nuno@browser.test", "Nuno"), AddUser("nick@browser.test", "Nick"));
        var look = AddWall("Look", lou, panels: 1, seed: 140);
        SeedLookOver.Add(db, look.Wall, db.WallPanels.Local.Single(p => p.WallId == look.Wall.Id), lou.Id);
        var pam = AddUser("pam@browser.test", "Pam");
        var busy = AddWall("Busy", pam, panels: 1, seed: 160);
        SeedBusyWall.Add(db, busy.Wall, db.WallPanels.Local.Single(p => p.WallId == busy.Wall.Id));
        SeedSignIn.Add(db);
        var circuit = SeedBusyWall.AddCircuit(db, busy.Wall, pam.Id);
        var (tara, tess) = SeedWallTraining();
        var training = await SeedTraining.AddAsync(db, settings, tess.Id);
        await SeedTrainingReview.AddAsync(db, settings, tess.Id);
        var readers = SeedTraining.AddReaders(db, name => AddUser($"{name}@browser.test", name));
        var walkers = await SeedTrainingWalkers.AddAsync(db, "Look over chromium 0", name => AddUser($"{name}@browser.test", name));
        var quinn = AddUser("quinn@browser.test", "Quinn");
        var remy = AddUser("remy@browser.test", "Remy");
        var updateReady = AddWall("Update ready", quinn, panels: 1, seed: 145);
        SeedUpdateReady.Add(db, updateReady.Wall, quinn.Id, remy.Id);
        var updateReadyKiosk = AddKioskKey(updateReady.Wall.Id, quinn.Id);
        var ottilie = AddUser("ottilie@browser.test", "Ottilie");
        var waiting = new[] { "chromium", "webkit" }.ToDictionary(e => e, e => AddUser($"nando-{e}@browser.test", $"Nando {e}"));
        foreach (var (engine, owner) in waiting)
        {
            SeedAttention.Add(db, AddWall($"Waiting {engine}", owner, panels: 1, seed: 145).Wall.Id, ottilie.Id);
        }

        var sina = AddUser("sina@browser.test", "Sina");
        var timo = AddUser("timo@browser.test", "Timo");
        var scanRuns = AddWall("Scan runs", sina, panels: 0, seed: 0);
        var scanModel = AddWall("Scan model", sina, panels: 0, seed: 0);
        var scanFailed = AddWall("Scan failed", sina, panels: 0, seed: 0);
        var scanUpdateFailed = AddWall("Scan update failed", sina, panels: 0, seed: 0);
        var scanNotChecked = AddWall("Scan not checked", sina, panels: 0, seed: 0);
        SeedScanLine.Add(
            db, sina.Id, timo.Id, scanRuns.Wall.Id, scanModel.Wall.Id, scanFailed.Wall.Id, scanUpdateFailed.Wall.Id, scanNotChecked.Wall.Id);
        var scanOnly = new[] { "chromium", "webkit" }.ToDictionary(b => b, b => AddWall($"Scan only {b}", sina, panels: 1, seed: 170));
        foreach (var only in scanOnly.Values)
        {
            SeedScanLine.AddOnlyScan(db, only.Wall, sina.Id);
        }

        var scanOwnHold = AddWall("Scan and an own hold", sina, panels: 1, seed: 170);
        SeedScanLine.AddScanWithOwnHold(db, scanOwnHold.Wall, sina.Id);

        var scanLive = new[] { "chromium", "webkit" }.ToDictionary(b => b, b => AddWall($"Scan live {b}", sina, panels: 1, seed: 170));
        foreach (var live in scanLive.Values)
        {
            SeedScanLine.AddUncheckedScan(db, live.Wall, sina.Id, timo.Id);
        }

        var scanReview = AddWall("Scan in review", sina, panels: 1, seed: 170);
        SeedScanLine.AddScanInReview(db, scanReview.Wall, sina.Id);

        var updateReview = AddWall("Update in review", sina, panels: 1, seed: 170);
        SeedUpdateReview.Add(db, updateReview.Wall, sina.Id);
        var ivo = AddUser("ivo@browser.test", "Ivo");
        var outlines = AddWall("Outlines in review", ivo, panels: 1, seed: 190);
        SeedOutlineReview.Add(db, outlines.Wall, ivo.Id);

        var modelChecks = AddModelChecks(sina);
        foreach (var (key, wall) in AddLeftOutWalls(sina))
        {
            modelChecks[key] = wall;
        }


        var hugo = AddUser("hugo@browser.test", "Hugo");
        var finn = AddUser("finn@browser.test", "Finn");
        var gym = SeedGym.Add(db, hugo, finn.Id, remy.Id, AddUser("nele@browser.test", "Nele"));
        var emptyGyms = SeedGym.AddEmpty(db, hugo.Id);
        var mapGyms = SeedGymMap.Add(db, hugo.Id);
        var tilda = AddUser("tilda@browser.test", "Tilda");

        // Adds a past session with boulders in Hugo's map gym (past-session-boulders.spec.mjs); what she logs shows to nobody else.
        var paula = AddUser("paula@browser.test", "Paula");
        var pauline = AddUser("pauline@browser.test", "Pauline");
        SeedGymMap.AddLogs(db, mapGyms["floors"].Sections["Mushroom"], tilda.Id);
        var walkGyms = SeedGymMap.AddForWalks(db, hugo.Id);
        var layerGyms = SeedGymMap.AddForLayers(db, hugo.Id);
        var kit = AddUser("kit@browser.test", "Kit");
        var pinMembers = Enumerable.Range(0, SeedTabletPin.Members).Select(i => AddUser($"pin{i}@browser.test", $"Pin climber {i}")).ToList();
        var tablet = SeedTabletPin.Add(db, AddWall("Tablet", kit, panels: 1, seed: 170).Wall.Id, pinMembers);
        var wes = AddUser("wes@browser.test", "Wes");
        var large = AddWall("Large", wes, panels: 1, seed: 180);
        var largePanel = db.WallPanels.Local.Single(p => p.WallId == large.Wall.Id);

        // At its panel's version, as Busy: a hold added in the editor is otherwise saved for a version nobody sees.
        large.Wall.CurrentGeneration = largePanel.Generation;
        SeedLargeWall.Add(db, large.Wall.Id, largePanel, wes.Id);
        var sid = AddUser("sid@browser.test", "Sid");
        var sharp = await SeedSharpPicture.AddAsync(db, captures, sid);
        var rudi = AddUser("rudi@browser.test", "Rudi");
        var mona = AddUser("mona@browser.test", "Mona");
        var moved = AddWall("Moved", mona, panels: 1, seed: 185);
        var movedBoulder = SeedMovedHold.Add(db, moved.Wall, db.WallPanels.Local.Single(p => p.WallId == moved.Wall.Id), mona.Id);
        SeedRunners.Add(db, AddWall("Runner shed", rudi, panels: 0, seed: 0).Wall, rudi.Id);
        var oda = AddUser("oda@browser.test", "Oda");
        var piet = AddUser("piet@browser.test", "Piet");
        var lookers = AddWall("Looked at", oda, panels: 1, seed: 195);
        SeedLookers.Add(db, lookers.Wall, db.WallPanels.Local.Single(p => p.WallId == lookers.Wall.Id), oda.Id, piet.Id);
        var wren = AddUser("wren@browser.test", "Wren");
        var spray = AddWall("Spray", wren, panels: 2, seed: 205);
        SeedTrainingWall.Add(db, spray.Wall.Id, wren.Id, tara.Id);

        // Finishing a look-over works once, so each browser has a wall of its own.
        var lookedChromium = AddWall("Spray look-over chromium", wren, panels: 1, seed: 215);
        var lookedWebkit = AddWall("Spray look-over webkit", wren, panels: 1, seed: 216);
        SeedTrainingWall.AwaitLookOver(db, lookedChromium.Wall, wren.Id);
        SeedTrainingWall.AwaitLookOver(db, lookedWebkit.Wall, wren.Id);

        // Owners who have not read Wall Training's text, one per browser: reading it works once.
        var vale = new[] { "chromium", "webkit" }.ToDictionary(b => b, b => AddUser($"vale-{b}@browser.test", $"Vale {b}"));
        var unread = vale.ToDictionary(v => v.Key, v => AddWall($"Spray unread {v.Key}", v.Value, panels: 1, seed: 217));
        foreach (var (browser, owner) in vale)
        {
            SeedTrainingWall.Add(db, unread[browser].Wall.Id, owner.Id, tara.Id, noticeRead: false);
        }
        var productOwners = new[] { "chromium", "webkit" }.ToDictionary(b => b, b => AddUser($"products-{b}@browser.test", $"Products {b}"));
        var productWalls = productOwners.ToDictionary(o => o.Key, o => AddWall($"Products {o.Key}", o.Value, panels: 1, seed: 230));
        foreach (var (engine, built) in productWalls)
        {
            SeedHoldProducts.Add(
                db, built.Wall, db.WallPanels.Local.Single(p => p.WallId == built.Wall.Id), productOwners[engine].Id, engine);
        }

        var shapeOwners = new[] { "chromium", "webkit" }.ToDictionary(b => b, b => AddUser($"shapes-{b}@browser.test", $"Shapes {b}"));
        var shapeWalls = shapeOwners.ToDictionary(o => o.Key, o => AddWall($"Hold shapes {o.Key}", o.Value, panels: 1, seed: 240));
        var shapeBoulders = new Dictionary<string, Guid>();
        foreach (var (engine, built) in shapeWalls)
        {
            built.Wall.ShareToken = $"browser-shapes-{engine}";
            shapeBoulders[engine] = await SeedHoldShapes.AddAsync(
                db, settings, built.Wall, db.WallPanels.Local.Single(p => p.WallId == built.Wall.Id), shapeOwners[engine].Id, engine);
        }

        // Only for the landing page's pictures: the seeder runs from the repository's root (harness/environment.mjs).
        var showcase = Environment.GetEnvironmentVariable("BW_SHOWCASE") == "1" ? AddUser("alex@browser.test", "Alex") : null;
        var showcaseWall = Guid.Empty;
        var showcaseGym = Guid.Empty;
        if (showcase is not null)
        {
            var friends = new[] { "Sam", "Kim", "Robin", "Charlie" }.Select(n => AddUser($"{n.ToLowerInvariant()}-show@browser.test", n)).ToList();
            showcaseWall = SeedShowcase.Add(db, showcase, friends, Directory.GetCurrentDirectory());
            showcaseGym = SeedShowcaseGym.Add(db, showcase);
        }

        await db.SaveChangesAsync();

        var world = new SeededWorld(
            new Dictionary<string, SeededUser>(readers.Concat(walkers))
            {
                ["alice"] = new(alice.Id, alice.DisplayName),
                ["tara"] = new(tara.Id, tara.DisplayName),
                ["tess"] = new(tess.Id, tess.DisplayName),
                ["bob"] = new(bob.Id, bob.DisplayName),
                ["carol"] = new(carol.Id, carol.DisplayName),
                ["erin"] = new(erin.Id, erin.DisplayName),
                ["cora"] = new(cora.Id, cora.DisplayName),
                ["dave"] = new(dave.Id, dave.DisplayName),
                ["pia"] = new(pia.Id, pia.DisplayName),
                ["hana"] = new(hana.Id, hana.DisplayName),
                ["stella"] = new(stella.Id, stella.DisplayName),
                ["vera"] = new(vera.Id, vera.DisplayName),
                ["mona"] = new(mona.Id, mona.DisplayName),
                ["sid"] = new(sid.Id, sid.DisplayName),
                ["noor"] = new(noor.Id, noor.DisplayName),
                ["gina"] = new(gina.Id, gina.DisplayName),
                ["lena"] = new(lena.Id, lena.DisplayName),
                ["vic"] = new(vic.Id, vic.DisplayName),
                ["mia"] = new(mia.Id, mia.DisplayName),
                ["dina"] = new(dina.Id, dina.DisplayName),
                ["rhea"] = new(rhea.Id, rhea.DisplayName),
                ["max"] = new(max.Id, max.DisplayName),
                ["nia"] = new(nia.Id, nia.DisplayName),
                ["ola"] = new(ola.Id, ola.DisplayName),
                ["pella"] = new(pella.Id, pella.DisplayName),
                ["theo"] = new(theo.Id, theo.DisplayName),
                ["uma"] = new(uma.Id, uma.DisplayName),
                ["enya"] = new(enya.Id, enya.DisplayName),
                ["lou"] = new(lou.Id, lou.DisplayName),
                ["nils"] = new(nils.Id, nils.DisplayName),
                ["nora"] = new(nora.Id, nora.DisplayName),
                ["neva"] = new(neva.Id, neva.DisplayName),
                ["nuno"] = new(nuno.Id, nuno.DisplayName),
                ["nick"] = new(nick.Id, nick.DisplayName),
                ["nandoChromium"] = new(waiting["chromium"].Id, waiting["chromium"].DisplayName),
                ["nandoWebkit"] = new(waiting["webkit"].Id, waiting["webkit"].DisplayName),
                ["quinn"] = new(quinn.Id, quinn.DisplayName),
                ["remy"] = new(remy.Id, remy.DisplayName),
                ["sina"] = new(sina.Id, sina.DisplayName),
                ["ivo"] = new(ivo.Id, ivo.DisplayName),
                ["timo"] = new(timo.Id, timo.DisplayName),
                ["pam"] = new(pam.Id, pam.DisplayName),
                ["wes"] = new(wes.Id, wes.DisplayName),
                ["tilda"] = new(tilda.Id, tilda.DisplayName),
                ["past-chromium"] = new(paula.Id, paula.DisplayName),
                ["past-webkit"] = new(pauline.Id, pauline.DisplayName),
                ["hugo"] = new(hugo.Id, hugo.DisplayName),
                ["finn"] = new(finn.Id, finn.DisplayName),
                ["kit"] = new(kit.Id, kit.DisplayName),
                ["oda"] = new(oda.Id, oda.DisplayName),
                ["wren"] = new(wren.Id, wren.DisplayName),
                ["vale-chromium"] = new(vale["chromium"].Id, vale["chromium"].DisplayName),
                ["vale-webkit"] = new(vale["webkit"].Id, vale["webkit"].DisplayName),
                ["piet"] = new(piet.Id, piet.DisplayName),
                ["health-chromium"] = new(hedda.Id, hedda.DisplayName),
                ["health-webkit"] = new(heidi.Id, heidi.DisplayName),
                ["tick-chromium"] = new(tamsin.Id, tamsin.DisplayName),
                ["tick-webkit"] = new(tove.Id, tove.DisplayName),
                ["products-chromium"] = new(productOwners["chromium"].Id, productOwners["chromium"].DisplayName),
                ["products-webkit"] = new(productOwners["webkit"].Id, productOwners["webkit"].DisplayName),
                ["shapes-chromium"] = new(shapeOwners["chromium"].Id, shapeOwners["chromium"].DisplayName),
                ["shapes-webkit"] = new(shapeOwners["webkit"].Id, shapeOwners["webkit"].DisplayName),
            },
            new Dictionary<string, SeededWall>(modelChecks)
            {
                ["products-chromium"] = new(productWalls["chromium"].Wall.Id, productWalls["chromium"].Shas, null, null, null, null),
                ["products-webkit"] = new(productWalls["webkit"].Wall.Id, productWalls["webkit"].Shas, null, null, null, null),
                ["shapes-chromium"] = new(shapeWalls["chromium"].Wall.Id, shapeWalls["chromium"].Shas, null, null, null, null, shapeBoulders["chromium"]),
                ["shapes-webkit"] = new(shapeWalls["webkit"].Wall.Id, shapeWalls["webkit"].Shas, null, null, null, null, shapeBoulders["webkit"]),
                ["spray-chromium"] = new(lookedChromium.Wall.Id, lookedChromium.Shas, null, null, null, null),
                ["spray-webkit"] = new(lookedWebkit.Wall.Id, lookedWebkit.Shas, null, null, null, null),
                ["unread-chromium"] = new(unread["chromium"].Wall.Id, unread["chromium"].Shas, null, null, null, null),
                ["unread-webkit"] = new(unread["webkit"].Wall.Id, unread["webkit"].Shas, null, null, null, null),
                ["spray"] = new(spray.Wall.Id, spray.Shas, null, null, null, null),
                ["alpha"] = new(alpha.Wall.Id, alpha.Shas, geometry.Texture, geometry.Mask, geometry.Splat, thumbnail, boulderId),
                ["beta"] = new(beta.Wall.Id, beta.Shas, null, null, null, null),
                ["styled"] = new(styled.Wall.Id, styled.Shas, null, null, null, null),
                ["bobs"] = new(bobs.Wall.Id, bobs.Shas, null, null, null, null),
                ["social"] = new(socialWall.Wall.Id, socialWall.Shas, null, null, null, null),
                ["wide"] = new(wide.Wall.Id, wide.Shas, null, null, null, null),
                ["shapes"] = new(shapes.Wall.Id, shapes.Shas, null, null, null, null, shapesBoulder),
                ["variants"] = new(variants.Wall.Id, variants.Shas, null, null, null, null),
                ["moved"] = new(moved.Wall.Id, moved.Shas, null, null, null, null, movedBoulder),
                ["compare"] = new(compare.Wall.Id, compare.Shas, null, null, null, null, compareBoulder),
                ["grips"] = new(grips.Wall.Id, grips.Shas, null, null, null, null),
                ["landing"] = new(landing.Wall.Id, landing.Shas, null, null, null, null),
                ["open"] = new(open.Wall.Id, open.Shas, null, null, null, null),
                ["visit"] = new(visit.Wall.Id, visit.Shas, null, null, null, null),
                ["members"] = new(members.Wall.Id, members.Shas, null, null, null, null),
                ["model"] = new(model.Wall.Id, model.Shas, null, null, null, null),
                ["modelTwo"] = new(modelTwo.Wall.Id, modelTwo.Shas, null, null, null, null),
                ["undo"] = new(undo.Wall.Id, undo.Shas, null, null, null, null),
                ["foreign"] = new(foreign.Wall.Id, foreign.Shas, null, null, null, null),
                ["earlier"] = new(earlier.Wall.Id, earlier.Shas, null, null, null, null, earlierBoulder),
                ["lookers"] = new(lookers.Wall.Id, lookers.Shas, null, null, null, null),
                ["look"] = new(look.Wall.Id, look.Shas, null, null, null, null),
                ["busy"] = new(busy.Wall.Id, busy.Shas, null, null, null, null, circuit),
                ["large"] = new(large.Wall.Id, large.Shas, null, null, null, null),
                ["sharp"] = new(sharp.Id, [], null, null, null, null),
                ["updateReady"] = new(updateReady.Wall.Id, updateReady.Shas, null, null, null, null, Kiosk: updateReadyKiosk),
                ["scanRuns"] = new(scanRuns.Wall.Id, scanRuns.Shas, null, null, null, null),
                ["scanModel"] = new(scanModel.Wall.Id, scanModel.Shas, null, null, null, null),
                ["scanFailed"] = new(scanFailed.Wall.Id, scanFailed.Shas, null, null, null, null),
                ["scanUpdateFailed"] = new(scanUpdateFailed.Wall.Id, scanUpdateFailed.Shas, null, null, null, null),
                ["scanOnly-chromium"] = new(scanOnly["chromium"].Wall.Id, scanOnly["chromium"].Shas, null, null, null, null),
                ["scanOnly-webkit"] = new(scanOnly["webkit"].Wall.Id, scanOnly["webkit"].Shas, null, null, null, null),
                ["scanOwnHold"] = new(scanOwnHold.Wall.Id, scanOwnHold.Shas, null, null, null, null),
                ["scanLive-chromium"] = new(scanLive["chromium"].Wall.Id, scanLive["chromium"].Shas, null, null, null, null),
                ["scanLive-webkit"] = new(scanLive["webkit"].Wall.Id, scanLive["webkit"].Shas, null, null, null, null),
                ["scanReview"] = new(scanReview.Wall.Id, scanReview.Shas, null, null, null, null),
                ["updateReview"] = new(updateReview.Wall.Id, updateReview.Shas, null, null, null, null),
                ["outlines"] = new(outlines.Wall.Id, outlines.Shas, null, null, null, null),
                ["scanNotChecked"] = new(scanNotChecked.Wall.Id, scanNotChecked.Shas, null, null, null, null),
            },
            kioskToken,
            alpha.Wall.ShareToken,
            social,
            multiPanel,
            expiredVisitToken,
            gym,
            emptyGyms,
            mapGyms,
            walkGyms,
            layerGyms,
            tablet,
            training);
        if (showcase is not null)
        {
            world.Users["showcase"] = new(showcase.Id, showcase.DisplayName);
            world.Walls["showcase"] = new(showcaseWall, [], null, null, null, null);
            world.MapGyms["showcase"] = new(showcaseGym, SeedShowcaseGym.Name, [], []);
        }

        return world;
    }

    // One boulder per browser project for the specs that log on a boulder (boulder-page-cleanup): the browsers share this
    // world, and no other spec lists or counts the Wide wall, so a log here cannot move another spec's numbers.
    private void AddSpecBoulders(Guid wallId, Guid setterId)
    {
        for (var i = 0; i < 3; i++)
        {
            db.Boulders.Add(new Boulder { WallId = wallId, Name = $"Logging boulder {i}", CreatedByUserId = setterId });
        }
    }

    private Dictionary<string, SeededWall> AddModelChecks(User owner)
    {
        string[] names = ["confirm-chromium", "confirm-webkit", "drop-chromium", "drop-webkit", "sure", "angle", "content", "other", "update"];
        var walls = new Dictionary<string, SeededWall>();
        foreach (var name in names)
        {
            var (wall, shas) = AddWall(name == "confirm-chromium" ? "Cellar wall" : $"Cellar wall {name}", owner, panels: name == "content" ? 1 : 0, seed: 170);
            var scan = SeedModelCheck.Add(db, captures, wall, owner.Id, name);
            walls[$"modelCheck-{name}"] = new SeededWall(wall.Id, shas, null, null, null, null, Scan: scan);
        }

        SeedModelCheck.AddOtherModel(db, walls["modelCheck-other"].Id);
        SeedModelCheck.AddOpenUpdate(db, walls["modelCheck-update"].Id, owner.Id);
        return walls;
    }

    private Dictionary<string, SeededWall> AddLeftOutWalls(User owner)
    {
        string[] names = ["chromium", "webkit", "none"];
        var walls = new Dictionary<string, SeededWall>();
        foreach (var name in names)
        {
            var (wall, shas) = AddWall($"Attic wall {name}", owner, panels: 1, seed: 175);
            SeedModelCheck.AddInUse(db, wall, owner.Id, doubt: name != "none");
            walls[$"leftOut-{name}"] = new SeededWall(wall.Id, shas, null, null, null, null);
        }

        return walls;
    }

    private static string Hex(byte[] bytes) => ContentHash.ToHex(ContentHash.Of(bytes))!;

    private User AddUser(string email, string name)
    {
        // Agreed to the community rules already, so the one-time notice does not sit above every page under test.
        var user = new User
        {
            Identifier = $"{name}__{email}",
            DisplayName = name,
            Email = email,
            EmailVerified = true,
            TermsAcceptedAt = DateTimeOffset.UtcNow,
        };
        db.Users.Add(user);
        return user;
    }

    private (Wall Wall, List<string> Shas) AddWall(string name, User owner, int panels, int seed, int lastHeight = 1024)
    {
        var wall = new Wall { Name = name, OwnerId = owner.Id };
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = owner.Id, Role = WallRole.Admin });

        var shas = new List<string>();
        for (var col = 0; col < panels; col++)
        {
            // Wider than the fit cap (1920) so every rendition the fill asks for is a real downscale.
            var photo = SeedImages.Jpeg(2048, col == panels - 1 ? lastHeight : 1024, seed + col);
            db.WallPanels.Add(new WallPanel { WallId = wall.Id, Col = col, Row = 0, Photo = photo, PhotoContentType = "image/jpeg" });
            shas.Add(Hex(photo));
        }

        return (wall, shas);
    }

    private async Task<(string Texture, string Mask, string Splat)> AddGeometryAsync(Guid wallId)
    {
        var texture = SeedImages.Jpeg(512, 512, 99);
        var mask = SeedImages.Png(256, 256);
        var splat = SeedImages.Bytes(4096, 7);
        var model = new WallGeometryModel { WallId = wallId, Json = "{}", Source = "browser-seed", IsActive = true };
        db.WallGeometryModels.Add(model);
        db.WallGeometryTextures.Add(new WallGeometryTexture
        {
            GeometryModelId = model.Id, FacetId = "F1",
            StoredPath = await captures.SaveAsync(texture, ".jpg", default), SizeBytes = texture.Length, Sha256 = ContentHash.Of(texture),
            MaskStoredPath = await captures.SaveAsync(mask, ".png", default), MaskSizeBytes = mask.Length, MaskSha256 = ContentHash.Of(mask),
        });
        db.WallGeometrySplats.Add(new WallGeometrySplat
        {
            GeometryModelId = model.Id, StoredPath = await captures.SaveAsync(splat, ".spz", default),
            SizeBytes = splat.Length, Sha256 = ContentHash.Of(splat), SplatCount = 1000, FrameJson = "{}",
        });
        return (Hex(texture), Hex(mask), Hex(splat));
    }

    // Plain boulders (no photo, no holds) one minute apart, so the newest-first list has a fixed order.
    // Eight boulders, six of them tagged, every style at least once: tension 2, dynamic 1, funky 1, endurance 1, power 2,
    // technical 1 (the style cards' counts); the last two carry none.
    private void AddStyledBoulders(Guid wallId, Guid setterId)
    {
        BoulderStyle[] styles =
        [
            BoulderStyle.Tension | BoulderStyle.Power, BoulderStyle.Dynamic, BoulderStyle.Funky,
            BoulderStyle.Endurance | BoulderStyle.Tension, BoulderStyle.Technical, BoulderStyle.Power,
            BoulderStyle.None, BoulderStyle.None,
        ];
        var start = DateTimeOffset.UtcNow.AddHours(-1);
        for (var i = 0; i < styles.Length; i++)
        {
            db.Boulders.Add(new Boulder { WallId = wallId, Name = $"Styled boulder {i + 1}", CreatedByUserId = setterId, CreatedAt = start.AddMinutes(i), Styles = styles[i] });
        }
    }

    private void AddListBoulders(Guid wallId, Guid setterId, int count)
    {
        var start = DateTimeOffset.UtcNow.AddHours(-1);
        for (var i = 1; i <= count; i++)
        {
            db.Boulders.Add(new Boulder { WallId = wallId, Name = $"List boulder {i:00}", CreatedByUserId = setterId, CreatedAt = start.AddMinutes(i) });
        }
    }

    private (string Thumbnail, Guid BoulderId) AddVideoThumbnail(Guid wallId, Guid uploaderId)
    {
        var thumbnail = SeedImages.Jpeg(320, 180, 42);
        var boulder = new Boulder { WallId = wallId, Name = "Seeded boulder", CreatedByUserId = uploaderId, CustomRule = "No heel hooks <b>here</b>" };
        db.Boulders.Add(boulder);
        db.BetaVideos.Add(new BetaVideo { BoulderId = boulder.Id, UploadedByUserId = uploaderId, ContentType = "video/mp4", Thumbnail = thumbnail, MetadataRemovedAt = DateTimeOffset.UtcNow });
        return (Hex(thumbnail), boulder.Id);
    }

    // A tick and a favourite of the user on the boulder: their own marks (/api/me/walls/{w}/mine, PR 3.4).
    private void AddMarks(Guid boulderId, Guid userId, AttemptType type)
    {
        db.Attempts.Add(new Attempt { BoulderId = boulderId, UserId = userId, Type = type });
        db.BoulderFavorites.Add(new BoulderFavorite { BoulderId = boulderId, UserId = userId });
    }

    private string AddKioskKey(Guid wallId, Guid ownerId)
    {
        var (token, prefix) = ApiKeyTokens.Create();
        db.ApiKeys.Add(new ApiKey
        {
            Name = "Browser harness tablet", Scope = ApiKeyScope.Kiosk, UserId = ownerId, WallId = wallId,
            KeyHash = ApiKeyTokens.Hash(token), Prefix = prefix,
        });
        return token;
    }
}

internal sealed record SeededWorld(
    Dictionary<string, SeededUser> Users, Dictionary<string, SeededWall> Walls, string KioskToken, string ShareToken, SeededSocial Social,
    SeededMultiPanel MultiPanel, string ExpiredVisitToken, SeededGym Gym,
    Dictionary<string, Guid> EmptyGyms, Dictionary<string, SeededGym> MapGyms,
    Dictionary<string, SeededGym> WalkGyms, Dictionary<string, SeededGym> LayerGyms, SeededTablet Tablet, Guid Training);

internal sealed record SeededUser(Guid Id, string Name);

internal sealed record SeededWall(
    Guid Id, List<string> Panels, string? Texture, string? Mask, string? Splat, string? Thumbnail, Guid? Boulder = null,
    string? Kiosk = null, Guid? Scan = null);
