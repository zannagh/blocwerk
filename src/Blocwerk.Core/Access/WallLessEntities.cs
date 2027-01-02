// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Access;

/// <summary>
/// The entity types no wall has anything to do with, which a guest therefore saves like anybody. A new type that the
/// model does not tie to a wall must be added here, or a guest's save of it is refused; a model test says so first.
/// </summary>
internal static class WallLessEntities
{
    public static readonly IReadOnlySet<Type> Types = new HashSet<Type>
    {
        // The person's account and sign-in.
        typeof(User), typeof(UserIdentity), typeof(AppleLink), typeof(AppleSignInNonce), typeof(DeviceLinkCode),
        typeof(EmailVerificationCode), typeof(PushSubscription), typeof(RefreshToken), typeof(RecoveryCode), typeof(AppleGrant),

        // Who the person blocked: hidden from them on every wall alike.
        typeof(UserBlock),

        // A person's own stars on gyms and the filter they left on a gym's map: no wall's.
        typeof(GymFavourite), typeof(GymMapFilterMemory),

        // Their own training log and what they imported into it.
        typeof(Activity), typeof(HangboardSession), typeof(PullupSession), typeof(ExternalAscent), typeof(ExternalGym),
        typeof(GymGradePoint), typeof(UserGradeMapping), typeof(TopLoggerConnection), typeof(DeletedExternalAscent),

        // The app's own bookkeeping: replay receipts, the feed's epoch, the change journal, and the detection cache of a
        // hold search (keyed by a stored file, and only an editor can start one). The journal's three are in
        // GuestWriteExemptions too, on purpose: either list alone lets them pass.
        typeof(DeviceWriteReceipt), typeof(FeedEpoch), typeof(ChangeJournalBatch), typeof(ChangeJournalEntry),
        typeof(JournalBlob), typeof(CaptureDetectionRecord),

        // A person's own 3D runner; which walls it serves are rows of their own, which name the wall. A gym's runner names the
        // gym instead; only the gym's admins make one (GpuRunnerService).
        typeof(GpuRunner), typeof(GpuRunnerGym),

        // The installation's runner wake, and since when guests read comments: one row each of the app's own state, no wall's.
        typeof(RunnerWakeState), typeof(GuestContentStart),

        // Wall Training: a person's own photos, and who may upload them. Access is decided by TrainingGate.
        typeof(TrainingAccess), typeof(TrainingNoticeRead), typeof(TrainingProject), typeof(TrainingBundle), typeof(TrainingExport), typeof(TrainingSplit),
        typeof(TrainingInstanceSetting), typeof(TrainingGuest),

        // A gym and who maintains it: a place of its own that contains walls. Who may change it is decided by GymService.
        typeof(Gym), typeof(GymMember), typeof(GymLogEntry), typeof(GymInvitation), typeof(GymBar), typeof(GymRequest), typeof(GymClaim),
        typeof(GymGradeLevel),

        // A person asking for one more home wall: about their account, on no wall. Decided by WallAllowanceService.
        typeof(WallRequest),

        // A gym's map: drawn and published by the gym's people, on no wall. Who may is decided by GymMapService.
        typeof(GymPlan), typeof(GymPlanVersion), typeof(GymPlanPicture),

        // A person's own climbs logged by grade in a gym: part of their training log, on no wall.
        typeof(GymAscent),

        // A person's own kept hold scans and their room for them: on no wall. Reached only by owner and id.
        typeof(HoldScan), typeof(HoldScanAllowance),

        // The shared hold catalogue: every wall picks from it, so it belongs to none. Who may change it is decided by
        // HoldProductRights (its creator and app admins); a hold that is a product names its wall itself.
        typeof(HoldManufacturer), typeof(HoldProduct),

        // Painted points, kept by their own hash: on no wall. A paint counts only once a shape's grips name it, and the
        // shape's row names its wall.
        typeof(HoldGripPaint),
    };
}
