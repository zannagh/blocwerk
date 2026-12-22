/*
 * Stops what the harness started when a run is cut short. Playwright calls the teardown only after a setup that
 * returned and a run that ended by itself or by one Ctrl-C; a signal during the setup, a SIGTERM or SIGHUP (a closed
 * terminal, a timeout that kills the runner) or a second Ctrl-C left the app and the Postgres container running.
 *
 *   - SIGTERM and SIGHUP, and SIGINT while the setup runs: stop everything, then exit with the signal's code. The
 *     teardown knows only what the setup has registered with it so far, so `stopNow` always runs after it, too.
 *   - SIGINT after the setup is left to Playwright, which ends the run and calls the teardown.
 *   - Any other exit that skipped the teardown: `stopNow`, which may only do synchronous work.
 */
const SIGNALS = { SIGINT: 130, SIGTERM: 143, SIGHUP: 129 };

/**
 * @param {() => Promise<void>} stop The teardown; must be safe to call twice.
 * @param {() => void} stopNow The same, synchronously and as far as that goes, for the process's exit.
 * @returns {{ ready: () => void, release: () => void }} `ready` once the setup returned, `release` after the teardown.
 */
export function guardRun(stop, stopNow) {
    const handlers = new Map();
    const onExit = () => stopNow();
    const forget = signal => {
        process.removeListener(signal, handlers.get(signal));
        handlers.delete(signal);
    };
    for (const [signal, code] of Object.entries(SIGNALS)) {
        const handler = () => {
            stop().catch(() => undefined).finally(() => {
                stopNow();
                process.exit(code);
            });
        };
        handlers.set(signal, handler);
        process.on(signal, handler);
    }
    process.on('exit', onExit);
    return {
        ready: () => forget('SIGINT'),
        release: () => {
            [...handlers.keys()].forEach(forget);
            process.removeListener('exit', onExit);
        }
    };
}
