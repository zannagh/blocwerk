// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The training routes that save a session set by set, in the API reference.</summary>
internal static partial class ApiDocsData
{
    private static ApiParamDoc[] TrainingKey => [new("key", "path", "A random id you make once per session.")];

    private static ApiEndpointDoc[] TrainingByKeyEndpoints =>
    [
        new("PUT", "/api/v1/me/training/hangboard/by-key/{key}",
            "Saves a hangboard session with all its sets so far. Send it after every set: the first creates the session, later ones update it.",
            TrainingKey,
            "{\n  \"revision\": 2,\n  \"edgeSizeMm\": 20,\n  \"additionalWeightKg\": 10,\n  \"durationSeconds\": 14,\n  \"sets\": 2,"
                + "\n  \"startedAt\": \"2026-12-23T18:00:00Z\",\n  \"lastSetAt\": \"2026-12-23T18:04:00Z\"\n}",
            "// one hangboard item, as under GET /training",
            "durationSeconds is the total over all sets. revision counts up with every change, from 1; one that is not higher than the saved one changes nothing. The times are optional and mean now. 410 after a DELETE."),
        new("PUT", "/api/v1/me/training/pullups/by-key/{key}",
            "Saves a pull-up session with all its sets so far, in the same way.",
            TrainingKey,
            "{\n  \"revision\": 2,\n  \"repetitions\": 16,\n  \"additionalWeightKg\": 0,\n  \"sets\": 2,"
                + "\n  \"startedAt\": \"2026-12-23T18:00:00Z\",\n  \"lastSetAt\": \"2026-12-23T18:04:00Z\"\n}",
            "// one pullup item, as under GET /training",
            "repetitions is the total over all sets. revision, times and 410 as for the hangboard."),
        new("DELETE", "/api/v1/me/training/hangboard/by-key/{key}", "Throws away the hangboard session with this key.",
            TrainingKey, null, null, "204 No Content, also when there is none. A PUT that arrives later does not bring it back."),
        new("DELETE", "/api/v1/me/training/pullups/by-key/{key}", "Throws away the pull-up session with this key.",
            TrainingKey, null, null, "204 No Content, also when there is none. A PUT that arrives later does not bring it back."),
    ];
}
