// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.Guests;

/// <summary>
/// The write routes with no wall in their path, and why a guest may reach them. "Data guard" routes name the wall in
/// their body or through a row; <c>GuestWriteInterceptor</c> refuses them when they save (<see cref="GuestWriteGuardTests"/>).
/// </summary>
internal static class GuestRoutesWithoutAWall
{
    private const string Account = "The caller's own account or sign-in; no wall data.";
    private const string Training = "The caller's own training log; no wall data.";
    private const string Guarded = "Data guard: the wall is named in the body or through a row the save touches.";
    private const string Tablet = "Tablet registration and sessions; any write as a picked guest meets the data guard.";
    private const string Operator = "Installation key or app administrator.";
    private const string GymLog = "The caller's own climbs and session in a gym, logged by grade: on no wall, so no wall's guest rule applies.";
    private const string PastLogging = "The caller's own session added afterwards: it opens on a home wall only for a member, and its ticks go through the attempt route's own rules.";
    private const string PastChange = "The caller's own session added afterwards and its climbs: only their own rows move, and each ticked boulder must have hung on the new day.";
    private const string GradeLog = "The caller's own climbs and sessions logged by grade in no gym, and a session added afterwards: on no wall, so no wall's guest rule applies.";
    private const string Gym = "A gym and its maintainers; no wall data. On the gym's walls a guest's own member row still meets the data guard.";

    private const string GymSetting = "The caller's own star on a gym and the filter they left on its map: no wall data, no wall's guest rule.";

    private const string Claim = "The caller's own claim on a gym; no wall data.";
    private const string Suggestion = "The caller's own suggestion of a gym; no wall data.";

    private const string Section = "A gym's section, which has no members and so no guest: the gym's own roles and climber rule decide.";

    private const string SettingPlan = "The dates of a gym's resets; no wall data, and only who runs the gym changes them.";

    private const string WallTraining = "The caller's own training photo, no wall; needs the instance switch (TrainingGate).";

    public static readonly IReadOnlyDictionary<string, string> Reasons = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["DELETE api/v1/me/api-key"] = Account,
        ["POST api/v1/me/apple"] = Account,
        ["DELETE api/v1/me/apple"] = Account,
        ["PUT api/v1/me/devices/apns"] = Account,
        ["DELETE api/v1/me/devices/apns"] = Account,
        ["POST api/v1/me/terms"] = Account,
        ["POST api/v1/me/public-wall-notice/seen"] = Account,
        ["PUT api/v1/me/avatar"] = Account,
        ["DELETE api/v1/me/avatar"] = Account,
        ["PATCH api/v1/me/profile"] = Account,
        ["PATCH api/v1/me/progression"] = Account,
        ["PUT api/v1/me/blocks/{userId:guid}"] = "The caller's own block list; the report it files for the app admins is one a guest may file.",
        ["DELETE api/v1/me/blocks/{userId:guid}"] = Account,
        ["PATCH api/v1/me/activities/{activityId:guid}"] = Training,
        ["DELETE api/v1/me/activities/{activityId:guid}"] = Guarded,
        ["PUT api/v1/me/activities/{activityId:guid}/effort"] = Training,
        ["PUT api/v1/me/activities/{activityId:guid}/rating"] = Training,
        ["PUT api/v1/me/health"] = Account,
        ["PUT api/v1/me/health/ratings-count"] = Account,
        ["PUT api/v1/me/activities/{activityId:guid}/time"] = Training,
        ["DELETE api/v1/me/activities/{activityId:guid}/time"] = Training,
        ["POST api/v1/me/training/hangboard"] = Training,
        ["POST api/v1/me/training/pullups"] = Training,
        ["DELETE api/v1/me/training/hangboard/{id:guid}"] = Training,
        ["DELETE api/v1/me/training/pullups/{id:guid}"] = Training,
        ["PUT api/v1/me/training/hangboard/by-key/{key:guid}"] = Training,
        ["PUT api/v1/me/training/pullups/by-key/{key:guid}"] = Training,
        ["DELETE api/v1/me/training/hangboard/by-key/{key:guid}"] = Training,
        ["DELETE api/v1/me/training/pullups/by-key/{key:guid}"] = Training,
        ["POST api/v1/me/attempts"] = Guarded,
        ["DELETE api/v1/me/attempts/{id:guid}"] = Guarded,
        ["PUT api/v1/me/attempts/{id:guid}/time"] = Guarded,
        ["POST api/v1/me/ratings"] = Guarded,
        ["POST api/v1/me/favorites"] = Guarded,
        ["POST api/v1/me/projects"] = Guarded,
        ["POST api/v1/me/comments"] = Guarded,
        ["POST api/v1/me/sessions"] = Guarded,
        ["POST api/v1/me/sessions/end"] = "Ends the caller's own open session, which a guest may.",
        ["POST api/v1/me/sessions/{sessionId:guid}/finish"] = "Ends one of the caller's own sessions, which a guest may.",
        ["PUT api/v1/me/sessions/{sessionId:guid}/project"] = Guarded,
        ["POST api/v1/me/sessions/{sessionId:guid}/keep"] = Guarded,
        ["POST api/offline/attempts"] = Guarded,
        ["POST api/offline/ratings"] = Guarded,
        ["POST api/offline/favorites"] = Guarded,
        ["POST api/offline/projects"] = Guarded,
        ["POST api/offline/comments"] = Guarded,
        ["POST api/offline/boulders"] = Guarded,
        ["POST api/offline/boulders/{id:guid}"] = Guarded,
        ["POST api/wall-training/projects"] = WallTraining,
        ["POST api/v1/me/wall-training/notice"] = WallTraining,
        ["POST api/v1/me/wall-training/projects"] = WallTraining,
        ["PATCH api/v1/me/wall-training/projects/{projectId:guid}"] = WallTraining,
        ["PUT api/v1/me/wall-training/projects/{projectId:guid}/rights"] = WallTraining,
        ["DELETE api/v1/me/wall-training/projects/{projectId:guid}"] = WallTraining,
        ["POST api/v1/me/wall-training/projects/{projectId:guid}/edit-again"] = WallTraining,
        ["POST api/v1/me/wall-training/projects/{projectId:guid}/withdraw"] = WallTraining,
        ["PUT api/v1/me/wall-training/projects/{projectId:guid}/draft"] = WallTraining,
        ["PUT api/v1/me/wall-training/projects/{projectId:guid}/areas"] = WallTraining,
        ["PUT api/v1/me/wall-training/projects/{projectId:guid}/holds/{holdId:guid}/right"] = WallTraining,
        ["POST api/v1/me/wall-training/projects/{projectId:guid}/detect-again"] = WallTraining,
        ["POST api/v1/me/wall-training/projects/{projectId:guid}/confirm"] = WallTraining,
        ["POST api/v1/me/wall-training/projects/{projectId:guid}/holds/merge"] = WallTraining,
        ["POST api/v1/me/wall-training/projects/{projectId:guid}/holds/merge/preview"] = WallTraining,
        ["POST api/v1/me/wall-training/projects/{projectId:guid}/holds/{holdId:guid}/split"] = WallTraining,
        ["POST api/v1/me/wall-training/projects/{projectId:guid}/holds/{holdId:guid}/split/preview"] = WallTraining,
        ["POST api/v1/me/wall-training/projects/{projectId:guid}/holds/tools/{batchId:guid}/undo"] = WallTraining,
        ["POST api/v1/walls"] = "Creates the caller's own new wall.",
        ["POST api/v1/gyms"] = Gym,
        ["POST api/v1/gyms/requests"] = Suggestion,
        ["DELETE api/v1/gyms/requests/{requestId:guid}"] = Suggestion,
        ["POST api/v1/gyms/{gymId:guid}/claims"] = Claim,
        ["DELETE api/v1/gyms/claims/{claimId:guid}"] = Claim,
        ["PUT api/v1/gyms/{gymId:guid}"] = Gym,
        ["PUT api/v1/gyms/{gymId:guid}/climbers-add-boulders"] = Gym,
        ["PUT api/v1/gyms/{gymId:guid}/setting-plan"] = SettingPlan,
        ["POST api/v1/gyms/{gymId:guid}/setting-plan/clear"] = SettingPlan,
        ["PUT api/v1/gyms/{gymId:guid}/setting-plan/usual-finish"] = SettingPlan,
        ["PUT api/v1/gyms/{gymId:guid}/favourite"] = GymSetting,
        ["PUT api/v1/gyms/{gymId:guid}/map-filter"] = GymSetting,
        ["DELETE api/v1/gyms/{gymId:guid}/map-filter"] = GymSetting,
        ["PUT api/v1/gyms/{gymId:guid}/members/{userId:guid}"] = Gym,
        ["DELETE api/v1/gyms/{gymId:guid}/members/{userId:guid}"] = Gym,
        ["POST api/v1/gyms/{gymId:guid}/invitations"] = Gym,
        ["DELETE api/v1/gyms/{gymId:guid}/invitations/{invitationId:guid}"] = Gym,
        ["POST api/v1/gyms/invitations/open"] = Gym,
        ["POST api/v1/gyms/invitations/accept"] = Gym,
        ["POST api/v1/gyms/{gymId:guid}/reports/{reportId:guid}/dismiss"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/reports/{reportId:guid}/remove"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/reports/{reportId:guid}/bar"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/bars"] = Section,
        ["DELETE api/v1/gyms/{gymId:guid}/bars/{barId:guid}"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/bars/{barId:guid}/take-down"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/sections"] = Section,
        ["PUT api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/close"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/open"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/reset"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/undo-reset"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/sections/{sectionId:guid}/boulders"] = Section,
        ["PUT api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/archive"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/bring-back"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/boulders/{boulderId:guid}/bring-back-all"] = Section,
        ["POST api/v1/gyms/{gymId:guid}/ascents"] = GymLog,
        ["DELETE api/v1/gyms/{gymId:guid}/ascents/{ascentId:guid}"] = GymLog,
        ["POST api/v1/gyms/{gymId:guid}/sessions"] = GymLog,
        ["POST api/v1/gyms/{gymId:guid}/sessions/{sessionId:guid}/finish"] = GymLog,
        ["POST api/v1/gyms/{gymId:guid}/sessions/{sessionId:guid}/keep"] = GymLog,
        ["DELETE api/v1/me/gym-ascents/{ascentId:guid}"] = GymLog,
        ["PUT api/v1/me/gym-ascents/{ascentId:guid}/time"] = GymLog,
        ["POST api/v1/me/grade-ascents"] = GradeLog,
        ["DELETE api/v1/me/grade-ascents/{ascentId:guid}"] = GradeLog,
        ["POST api/v1/me/sessions/grades"] = GradeLog,
        ["POST api/v1/me/sessions/past"] = GradeLog,
        ["POST api/v1/me/sessions/past/open"] = PastLogging,
        ["POST api/v1/me/sessions/{sessionId:guid}/finish-logging"] = PastLogging,
        ["PUT api/v1/me/sessions/{sessionId:guid}/time"] = PastChange,
        ["POST api/v1/join/{token}"] = "Joining never changes an existing membership, and a former guest rejoins as a guest.",
        ["POST visit/{token}/start"] = "A visitor link, used without an account.",
        ["POST device-link/confirm"] = Account,
        ["POST api/device-link/token"] = Account,
        ["POST api/device-link/password"] = Account,
        ["POST api/device-link/apple"] = Account,
        ["POST api/device-link/apple/nonce"] = Account,
        ["POST kiosk/register"] = Tablet,
        ["POST kiosk/pair/complete"] = Tablet,
        ["POST kiosk/act-as"] = Tablet,
        ["POST kiosk/release"] = Tablet,
        ["POST kiosk/unregister"] = Tablet,
        ["POST api/v1/maintenance/announce"] = Operator,
        ["POST api/v1/maintenance/flush-edits"] = Operator,
        ["POST api/v1/maintenance/update-soon"] = Operator,
        ["POST api/v1/admin/capture-imports"] = Operator,
        ["PUT api/v1/admin/capture-imports/{importId:guid}/files/{name}"] = Operator,
        ["POST api/v1/admin/capture-imports/{importId:guid}/commit"] = Operator,
        ["DELETE api/v1/admin/capture-imports/{importId:guid}"] = Operator,
        ["POST api/v1/admin/journal/replay"] = Operator,
        ["POST api/v1/admin/journal/batches/{batchId:guid}/revert"] = Operator,
        ["POST api/v1/admin/scan-view/import"] = Operator,
        ["POST api/v1/admin/reports/{reportId:guid}/dismiss"] = Operator,
        ["POST api/v1/admin/reports/{reportId:guid}/remove"] = Operator,
        ["POST api/v1/admin/users/{userId:guid}/suspend"] = Operator,
        ["POST api/v1/admin/users/{userId:guid}/unsuspend"] = Operator,
        ["POST api/admin/demo/from/{sourceWallId:guid}"] = Operator,
        ["POST api/admin/demo/{demoWallId:guid}/refresh"] = Operator,
        ["PUT api/admin/demo/{demoWallId:guid}/look-over"] = Operator,
        ["POST api/v1/reports"] = "A report changes no wall data: a guest may report what they see (GuestWriteExemptions).",
        ["POST api/v1/visit/{token}/start"] = "A guest without an account starts a read-only visit; nobody signed in may, and it changes no wall.",
        ["DELETE api/v1/runners/{runnerId:guid}"] = "A 3D runner's owner (or an installation admin) revokes it; a runner is no wall's data.",
        ["PUT api/v1/runners/{runnerId:guid}/shared"] = "Installation admins only; sharing a runner changes no wall.",
        ["POST api/diagnostics/photo-real"] = "A client's diagnostic report; writes a log line only.",
        ["POST api/probe/storage"] = "A client's diagnostic report; writes a log line only.",
    };
}
