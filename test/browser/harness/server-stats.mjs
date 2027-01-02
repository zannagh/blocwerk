/*
 * Server-side work, read from the app's own Prometheus endpoint (/metrics, forwarded by the proxy): how many full
 * wall loads and boulder-list reads ran, and how many ms the instrumented operations and the WallDetail component's
 * parameter passes took. A test diffs two readings around one navigation.
 *
 * The counters are the whole server's. A page an earlier test left while it was loading goes on up to a minute later
 * (the interop call it waits for times out then), so `boulderList:<wall>` tells one wall's reads from another's.
 */
const sum = (text, pattern) => {
    let total = 0;
    for (const line of text.split('\n')) {
        if (!line.startsWith('#') && pattern.test(line)) {
            total += Number(line.trim().split(/\s+/)[1]) || 0;
        }
    }
    return total;
};

const BOULDER_LIST = /^blocwerk_operation_duration_milliseconds_count\{[^}]*operation="BoulderFeedback\.GetBoulderList"[^}]*wall="([^"]+)"/;

const listReadsByWall = text => Object.fromEntries(text.split('\n')
    .map(line => [BOULDER_LIST.exec(line), Number(line.trim().split(/\s+/)[1]) || 0])
    .filter(([match]) => match)
    .map(([match, count]) => [`boulderList:${match[1]}`, count]));

export async function serverStats(page) {
    const text = await page.evaluate(async () => (await fetch('/metrics', { cache: 'no-store' })).text());
    return {
        wallGet: sum(text, /^blocwerk_operation_duration_milliseconds_count\{[^}]*operation="Wall\.Get"/),
        boulderList: sum(text, /^blocwerk_operation_duration_milliseconds_count\{[^}]*operation="BoulderFeedback\.GetBoulderList"/),
        operations: sum(text, /^blocwerk_operation_duration_milliseconds_count\{/),
        operationMs: sum(text, /^blocwerk_operation_duration_milliseconds_sum\{/),
        wallDetailPasses: sum(text, /^aspnetcore_components_update_parameters_duration_seconds_count\{[^}]*Pages\.Walls\.WallDetail"/),
        wallDetailMs: 1000 * sum(text, /^aspnetcore_components_update_parameters_duration_seconds_sum\{[^}]*Pages\.Walls\.WallDetail"/),
        componentMs: 1000 * sum(text, /^aspnetcore_components_update_parameters_duration_seconds_sum\{/),
        ...listReadsByWall(text),
    };
}

export function statsDelta(before, after) {
    return Object.fromEntries(Object.keys(after).map(k => [k, Math.round((after[k] - (before[k] ?? 0)) * 10) / 10]));
}
