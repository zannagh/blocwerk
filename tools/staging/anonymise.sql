-- Anonymise a restored production dump for the staging copy (experimental.blocwerk.app).
--
-- Run it once against the restored staging database, BEFORE the app starts (see README.md):
--     psql -v ON_ERROR_STOP=1 -f tools/staging/anonymise.sql "<staging connection string>"
-- It is one transaction and idempotent: a failure changes nothing, a second run changes nothing more.
-- Table and column names are the EF model's (src/Blocwerk.Core/Entities, Migrations/BlocwerkDbContextModelSnapshot.cs).
--
-- CHANGES (personal data and anything that grants access to the real world or to the real instance)
--   Users              Every person's DisplayName, and CustomDisplayName where one is set -> "Climber <id8>"; LoginUsername
--                      where one is set -> climber-<id without hyphens> (unique in the schema); Email -> user-<id>@staging.invalid;
--                      Identifier "{name}__{subject}" of OAuth users -> staging__{subject} (the provider-name part goes, the subject suffix stays: it is the sign-in fallback for accounts without a UserIdentities row,
--                      see LegacyIdentityResolver); avatars removed; TOTP secret/flag/last step and the last
--                      second-factor event with its time, failed-login
--                      count and lockout reset; PasswordHash -> NULL (no password sign-in on staging: sign in with GitHub,
--                      Google, Microsoft or Apple only; no reset either, as reset mails would go to @staging.invalid).
--                      The ghost user (system:*) is left alone, as are local__<random id> identifiers and
--                      the names of deleted accounts (the app wrote those).
--                      What people typed elsewhere (comments, descriptions, notes, names of walls and boulders, file names)
--                      stays as written and can name people.
--   UserIdentities     KEPT as is: (Provider, ProviderUserId) is what an OAuth sign-in resolves the account by, so a tester
--                      signing in with the same provider lands on their own account. The table holds nothing else personal
--                      (no e-mail, name, avatar or tokens; the app stores no provider tokens). Needs the OAuth client
--                      that issued the subjects, see README.md.
--   ApiKeys            deleted: personal, wall, kiosk-device and installation keys (kiosk registrations included).
--   PushSubscriptions  deleted: real browser endpoints and keys.
--   ApnsDevices        deleted: real iPhone push tokens (also gone with their device keys).
--   ContentReports     deleted: who reported whom, with their notes and the reported text.
--   UserBlocks         deleted: who blocked whom.
--   WallAccessRequests deleted: who asked to join which wall, with their notes and the names they gave.
--   RefreshTokens      deleted: login tokens (the new DataProtection key ring ends cookie sessions as well).
--   EmailVerificationCodes  deleted: pending verify-email / password-reset / signup codes (hold the address).
--   TopLoggerConnections    deleted: encrypted TopLogger access and refresh tokens.
--   Walls              ShareToken, JoinToken -> NULL: the links grant read access and membership; ChangeJournalEntries of
--                      walls lose them too.
--   RecoveryCodes      deleted: hashes of the codes that sign in without the authenticator.
--   DeviceLinkCodes    deleted: one-time codes an app exchanges for a personal API key.
--   WallVisitLinks     deleted: visitor links and 3D view links; token hashes and the redemption ids their cookies carry.
--   GymInvitations     deleted: open invitations to help run a gym; token hashes and who invited.
--   GymBars            deleted: who is barred from which gym, and by whom; so are the entries about it in GymLog (types 7, 8, 13).
--   GymRequests        deleted: who asked for which gym, with their reasons and the answers.
--   WallRequests       deleted: who asked for another wall, with their reasons and the answers.
--   GymClaims          deleted: who asked to maintain which gym, with their reasons (about themselves) and the answers.
--   GymPlans, GymPlanVersions   the map climbers see stays; drafts, older versions, the words typed about a version and who
--                      changed or published it go, and so does the plan of a gym that never published one. GymLog entries of
--                      type 20 (map published) get the ghost user as ActorId (the column is NOT NULL).
--   GymPlanPictures    deleted: the pictures a gym's people trace their map from, never shown to climbers.
--   AppleSignInNonces  deleted: spent Sign in with Apple nonce hashes.
--   AppleGrants        deleted: encrypted Apple refresh tokens. They are production's: staging must never withdraw them.
--   AppleLinks         KEPT like UserIdentities (the subject is what Sign in with Apple resolves the account by; no Apple
--                      token or e-mail is stored); LinkedFrom (a device name, often a person's name) -> NULL.
--   GpuJobs, RecognitionJobs  ClaimToken -> NULL: the token of the runner process that held the job.
--   WallMembers        kiosk PIN hash and length cleared (a 4-8 digit hash is trivially brute-forced).
--   GpuRunners         deleted (cascades to GpuRunnerWalls, GpuRunnerApprovals = pending approvals, GpuRunnerFailures);
--                      the app re-registers the instance runner from RECOGNITION__INSTANCEKEY on start.
--   RunnerWakeStates   deleted: the production wake in flight means nothing on staging.
--   HoldScans, HoldScanAllowances   deleted: a person's own scans of holds and their room for them; the files are not
--                      in the database.
--   TrainingProjects, TrainingBundles, TrainingExports, TrainingSplits, TrainingGuests   deleted: Wall Training photos are private to their
--                      owner (title, rights statement, licence text, author credit, labels, photo hashes), and the photo and
--                      bundle files live outside the database, so the rows would point at nothing here. TrainingAccesses
--                      and TrainingNoticeReads stay (user ids and dates): testers keep the feature switched on or off.
--                      TrainingInstanceSettings stays too: who Wall Training is open to, and which administrator id chose it.
--   WallTrainingConsents   deleted: an owner agreed for production, not for a copy.
--   Activities         Apple Health data: HealthStart, HealthEnd -> NULL; an Effort taken from Health (and its source) -> NULL.
--   Users              HealthSyncSince -> NULL too (the Health opt-in; the phone asks again), and TimeZoneId (hints at where somebody is).
-- KEPT: OAuth identities, Apple links, walls, panels, photos (bytea), holds, boulders, projects, ticks/attempts, ratings
-- (effort and session ratings the user chose in Blocwerk included), comments, users, memberships, roles, iPhone scan rows (WallScans) and device write receipts (DeviceWriteReceipts: replay
-- ids and row ids only). The schema has no outbound webhook or notification target tables, nor security
-- stamps or stored account-link intents (those are cookies). A new table or text/binary column must be handled here or
-- listed in kept-columns.txt (StagingColumnCoverageTests fails otherwise).

BEGIN;

UPDATE "Users"
SET "Email"           = CASE WHEN "Email" IS NULL THEN NULL ELSE 'user-' || "Id"::text || '@staging.invalid' END,
    "LoginUsername"   = CASE WHEN "LoginUsername" IS NULL OR "DeletedAt" IS NOT NULL THEN "LoginUsername" ELSE 'climber-' || replace("Id"::text, '-', '') END,
    "Identifier"      = CASE WHEN "Identifier" LIKE 'local\_\_%' THEN "Identifier"
                             ELSE 'staging__' || (string_to_array("Identifier", '__'))[cardinality(string_to_array("Identifier", '__'))] END,
    "DisplayName"     = CASE WHEN "DeletedAt" IS NOT NULL THEN "DisplayName" ELSE 'Climber ' || left("Id"::text, 8) END,
    "CustomDisplayName" = CASE WHEN "CustomDisplayName" IS NULL OR "DeletedAt" IS NOT NULL THEN "CustomDisplayName" ELSE 'Climber ' || left("Id"::text, 8) END,
    "AvatarImage"       = NULL,
    "AvatarContentType" = NULL,
    "AvatarSha256"      = NULL,
    "PasswordHash"      = NULL,
    "TotpSecretProtected" = NULL,
    "TotpEnabled"         = FALSE,
    "TotpLastUsedStep"    = NULL,
    "SecondFactorEvent"   = NULL,
    "SecondFactorEventAt" = NULL,
    "FailedAuthCount"     = 0,
    "LockoutUntil"        = NULL,
    "HealthSyncSince"     = NULL,
    "HealthRatingsCountSince" = NULL,
    "TimeZoneId"          = NULL
WHERE "Identifier" NOT LIKE 'system:%';

UPDATE "Walls" SET "ShareToken" = NULL, "JoinToken" = NULL WHERE "ShareToken" IS NOT NULL OR "JoinToken" IS NOT NULL;

UPDATE "ChangeJournalEntries"
SET "BeforeJson" = regexp_replace("BeforeJson", '"(ShareToken|JoinToken)"\s*:\s*"[^"]*"', '"\1":null', 'gi'),
    "AfterJson"  = regexp_replace("AfterJson",  '"(ShareToken|JoinToken)"\s*:\s*"[^"]*"', '"\1":null', 'gi')
WHERE "BeforeJson" ILIKE '%ShareToken%' OR "AfterJson" ILIKE '%ShareToken%'
   OR "BeforeJson" ILIKE '%JoinToken%' OR "AfterJson" ILIKE '%JoinToken%';

-- ActivityEffortSource.Health = 1.
UPDATE "Activities"
SET "HealthStart"  = NULL,
    "HealthEnd"    = NULL,
    "Effort"       = CASE WHEN "EffortSource" = 1 THEN NULL ELSE "Effort" END,
    "EffortSource" = CASE WHEN "EffortSource" = 1 THEN NULL ELSE "EffortSource" END
WHERE "HealthStart" IS NOT NULL OR "HealthEnd" IS NOT NULL OR "EffortSource" = 1;

UPDATE "WallMembers"
SET "KioskPinHash" = NULL, "KioskPinLength" = 0
WHERE "KioskPinHash" IS NOT NULL OR "KioskPinLength" <> 0;

UPDATE "AppleLinks" SET "LinkedFrom" = NULL WHERE "LinkedFrom" IS NOT NULL;
UPDATE "GpuJobs" SET "ClaimToken" = NULL WHERE "ClaimToken" IS NOT NULL;
UPDATE "RecognitionJobs" SET "ClaimToken" = NULL WHERE "ClaimToken" IS NOT NULL;

-- Only the published map of a gym stays, as every visitor of its page sees it.
DELETE FROM "GymPlans" WHERE "PublishedNumber" IS NULL;
DELETE FROM "GymPlanVersions" v
WHERE NOT EXISTS (SELECT 1 FROM "GymPlans" p WHERE p."GymId" = v."GymId" AND p."PublishedNumber" = v."Number");
UPDATE "GymPlans" SET "Draft" = NULL, "DraftById" = NULL, "DraftAt" = NULL
WHERE "Draft" IS NOT NULL OR "DraftById" IS NOT NULL OR "DraftAt" IS NOT NULL;
UPDATE "GymPlanVersions" SET "Summary" = 'Published', "PublishedById" = NULL
WHERE "Summary" <> 'Published' OR "PublishedById" IS NOT NULL;
-- GymLogType.MapPublished = 20; ActorId is NOT NULL, so the ghost user stands in.
UPDATE "GymLog" SET "ActorId" = (SELECT "Id" FROM "Users" WHERE "Identifier" = 'system:ghost')
WHERE "Type" = 20 AND "ActorId" <> (SELECT "Id" FROM "Users" WHERE "Identifier" = 'system:ghost');

-- The app admin's demo look-over keys on the source's real names and photo hashes.
DELETE FROM "DemoLookOverChoices";
-- The shapes' files are on disk and do not come with the database: without them the rows would offer dead buttons.
DELETE FROM "HoldProductModels";
-- Only shapes name a paint.
DELETE FROM "HoldGripPaints";

-- Kept hold scans are their owner's alone, and their files do not come with the database.
DELETE FROM "HoldScans";
DELETE FROM "HoldScanAllowances";

-- What people wrote about a grade is free text that names people; the discussions go with it.
DELETE FROM "GradeDiscussionMessages";
DELETE FROM "GradeDiscussions";
DELETE FROM "TrainingBundles";
DELETE FROM "TrainingProjects";
DELETE FROM "TrainingExports";
DELETE FROM "TrainingGuests";
DELETE FROM "TrainingSplits";
DELETE FROM "WallTrainingConsents";
DELETE FROM "RecoveryCodes";
DELETE FROM "DeviceLinkCodes";
DELETE FROM "WallVisitLinks";
DELETE FROM "GymInvitations";
DELETE FROM "GymBars";
DELETE FROM "GymLog" WHERE "Type" IN (7, 8, 13);
DELETE FROM "GymRequests";
DELETE FROM "GymClaims";
DELETE FROM "WallRequests";
UPDATE "SectionResetPlans" SET "SetById" = NULL;
DELETE FROM "GymFavourites";
DELETE FROM "GymMapFilterMemories";
DELETE FROM "GymPlanPictures";
DELETE FROM "AppleSignInNonces";
DELETE FROM "AppleGrants";
DELETE FROM "ApnsDevices";
DELETE FROM "ContentReports";
DELETE FROM "UserBlocks";
DELETE FROM "WallAccessRequests";
DELETE FROM "ApiKeys";
DELETE FROM "PushSubscriptions";
DELETE FROM "RefreshTokens";
DELETE FROM "EmailVerificationCodes";
DELETE FROM "TopLoggerConnections";
DELETE FROM "GpuRunnerApprovals";
DELETE FROM "GpuRunnerWalls";
DELETE FROM "GpuRunnerFailures";
DELETE FROM "GpuRunners";
DELETE FROM "RunnerWakeStates";

-- What is left in the cleared tables (all must be 0), and what remains of the personal columns.
-- (UserIdentities and AppleLinks are not among them: they are kept on purpose.)
SELECT t.name AS cleared, t.n AS rows_left FROM (
    SELECT 'ApiKeys' AS name, count(*) AS n FROM "ApiKeys"
    UNION ALL SELECT 'PushSubscriptions', count(*) FROM "PushSubscriptions"
    UNION ALL SELECT 'ApnsDevices', count(*) FROM "ApnsDevices"
    UNION ALL SELECT 'ContentReports', count(*) FROM "ContentReports"
    UNION ALL SELECT 'UserBlocks', count(*) FROM "UserBlocks"
    UNION ALL SELECT 'WallAccessRequests', count(*) FROM "WallAccessRequests"
    UNION ALL SELECT 'RefreshTokens', count(*) FROM "RefreshTokens"
    UNION ALL SELECT 'EmailVerificationCodes', count(*) FROM "EmailVerificationCodes"
    UNION ALL SELECT 'TopLoggerConnections', count(*) FROM "TopLoggerConnections"
    UNION ALL SELECT 'GpuRunnerApprovals', count(*) FROM "GpuRunnerApprovals"
    UNION ALL SELECT 'GpuRunnerWalls', count(*) FROM "GpuRunnerWalls"
    UNION ALL SELECT 'GpuRunnerFailures', count(*) FROM "GpuRunnerFailures"
    UNION ALL SELECT 'GpuRunners', count(*) FROM "GpuRunners"
    UNION ALL SELECT 'RunnerWakeStates', count(*) FROM "RunnerWakeStates"
    UNION ALL SELECT 'RecoveryCodes', count(*) FROM "RecoveryCodes"
    UNION ALL SELECT 'DeviceLinkCodes', count(*) FROM "DeviceLinkCodes"
    UNION ALL SELECT 'WallVisitLinks', count(*) FROM "WallVisitLinks"
    UNION ALL SELECT 'GymInvitations', count(*) FROM "GymInvitations"
    UNION ALL SELECT 'GymBars', count(*) FROM "GymBars"
    UNION ALL SELECT 'GradeDiscussions', count(*) FROM "GradeDiscussions"
    UNION ALL SELECT 'GradeDiscussionMessages', count(*) FROM "GradeDiscussionMessages"
    UNION ALL SELECT 'GymLog entries about bars', count(*) FROM "GymLog" WHERE "Type" IN (7, 8, 13)
    UNION ALL SELECT 'GymRequests', count(*) FROM "GymRequests"
    UNION ALL SELECT 'GymClaims', count(*) FROM "GymClaims"
    UNION ALL SELECT 'WallRequests', count(*) FROM "WallRequests"
    UNION ALL SELECT 'GymPlans with a draft or never published', count(*) FROM "GymPlans" WHERE "Draft" IS NOT NULL OR "DraftById" IS NOT NULL OR "DraftAt" IS NOT NULL OR "PublishedNumber" IS NULL
    UNION ALL SELECT 'GymPlanVersions with a person or typed words', count(*) FROM "GymPlanVersions" WHERE "PublishedById" IS NOT NULL OR "Summary" <> 'Published'
    UNION ALL SELECT 'GymLog map-published entries with a person', count(*) FROM "GymLog" WHERE "Type" = 20 AND "ActorId" <> (SELECT "Id" FROM "Users" WHERE "Identifier" = 'system:ghost')
    UNION ALL SELECT 'GymPlanPictures', count(*) FROM "GymPlanPictures"
    UNION ALL SELECT 'AppleSignInNonces', count(*) FROM "AppleSignInNonces"
    UNION ALL SELECT 'AppleGrants', count(*) FROM "AppleGrants"
    UNION ALL SELECT 'HoldScans', count(*) FROM "HoldScans"
    UNION ALL SELECT 'HoldScanAllowances', count(*) FROM "HoldScanAllowances"
    UNION ALL SELECT 'TrainingProjects', count(*) FROM "TrainingProjects"
    UNION ALL SELECT 'TrainingBundles', count(*) FROM "TrainingBundles"
    UNION ALL SELECT 'TrainingExports', count(*) FROM "TrainingExports"
    UNION ALL SELECT 'TrainingGuests', count(*) FROM "TrainingGuests"
    UNION ALL SELECT 'TrainingSplits', count(*) FROM "TrainingSplits"
    UNION ALL SELECT 'WallTrainingConsents', count(*) FROM "WallTrainingConsents"
    UNION ALL SELECT 'Activities with Health data', count(*) FROM "Activities" WHERE "HealthStart" IS NOT NULL OR "HealthEnd" IS NOT NULL OR "EffortSource" = 1
    UNION ALL SELECT 'Users with Health sync', count(*) FROM "Users" WHERE "HealthSyncSince" IS NOT NULL OR "HealthRatingsCountSince" IS NOT NULL
    UNION ALL SELECT 'AppleLinks with a device name', count(*) FROM "AppleLinks" WHERE "LinkedFrom" IS NOT NULL
    UNION ALL SELECT 'GpuJobs with a claim token', count(*) FROM "GpuJobs" WHERE "ClaimToken" IS NOT NULL
    UNION ALL SELECT 'RecognitionJobs with a claim token', count(*) FROM "RecognitionJobs" WHERE "ClaimToken" IS NOT NULL
    UNION ALL SELECT 'Users with a real name or login', count(*) FROM "Users"
        WHERE "Identifier" NOT LIKE 'system:%' AND "DeletedAt" IS NULL AND ("DisplayName" <> 'Climber ' || left("Id"::text, 8)
            OR "CustomDisplayName" <> 'Climber ' || left("Id"::text, 8)
            OR "LoginUsername" <> 'climber-' || replace("Id"::text, '-', ''))
    UNION ALL SELECT 'Users with a password hash', count(*) FROM "Users" WHERE "PasswordHash" IS NOT NULL
    UNION ALL SELECT 'Walls with ShareToken', count(*) FROM "Walls" WHERE "ShareToken" IS NOT NULL
    UNION ALL SELECT 'Walls with JoinToken', count(*) FROM "Walls" WHERE "JoinToken" IS NOT NULL
    UNION ALL SELECT 'WallMembers with kiosk PIN', count(*) FROM "WallMembers" WHERE "KioskPinHash" IS NOT NULL
    UNION ALL SELECT 'Users with TOTP', count(*) FROM "Users" WHERE "TotpEnabled" OR "TotpSecretProtected" IS NOT NULL
    UNION ALL SELECT 'Users with a second-factor event', count(*) FROM "Users" WHERE "SecondFactorEvent" IS NOT NULL OR "SecondFactorEventAt" IS NOT NULL
    UNION ALL SELECT 'Users with a real e-mail', count(*) FROM "Users" WHERE "Email" IS NOT NULL AND "Email" NOT LIKE '%@staging.invalid'
) t ORDER BY t.name;

COMMIT;
