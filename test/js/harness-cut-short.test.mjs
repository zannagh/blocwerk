// The browser harness's cleanup when a run is cut short (test/browser/harness/cut-short.mjs): what the setup started
// must not outlive a SIGTERM, a SIGHUP, a Ctrl-C during the setup or an exit that skipped the teardown. After the setup,
// Ctrl-C belongs to Playwright, which calls the teardown itself. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const script = path.join(path.dirname(fileURLToPath(import.meta.url)), 'fixtures', 'cut-short-run.mjs');

// Starts the stand-in and resolves with what it printed, once it has. A failing test leaves nothing running.
function start(t, mode) {
    const run = spawn(process.execPath, [script, mode], { stdio: ['ignore', 'pipe', 'inherit'] });
    const exit = new Promise(resolve => run.on('exit', (code, signal) => resolve(code ?? signal)));
    return new Promise((resolve, reject) => {
        run.stdout.once('data', data => {
            const said = JSON.parse(data.toString());
            t.after(() => [run.pid, said.pid].filter(alive).forEach(pid => process.kill(pid, 'SIGKILL')));
            resolve({ run, exit, ...said });
        });
        run.on('error', reject);
    });
}

function alive(pid) {
    try {
        process.kill(pid, 0);
        return true;
    } catch (e) {
        return false;
    }
}

async function untilGone(pid) {
    for (let i = 0; i < 100 && alive(pid); i++) {
        await new Promise(r => setTimeout(r, 50));
    }
    return !alive(pid);
}

for (const [signal, code] of [['SIGTERM', 143], ['SIGHUP', 129], ['SIGINT', 130]]) {
    test(`${signal} during the setup stops what was started and exits ${code}`, async t => {
        const { run, exit, pid } = await start(t, 'setup');
        assert.ok(alive(pid));
        run.kill(signal);
        assert.equal(await exit, code);
        assert.ok(await untilGone(pid), 'the started process is still running');
    });
}

test('a signal before the teardown knows what was started still stops it', async t => {
    const { run, exit, pid } = await start(t, 'early');
    run.kill('SIGTERM');
    assert.equal(await exit, 143);
    assert.ok(await untilGone(pid), 'the started process is still running');
});

test('an exit that skipped the teardown stops what was started', async t => {
    const { exit, pid } = await start(t, 'exit');
    assert.equal(await exit, 3);
    assert.ok(await untilGone(pid), 'the started process is still running');
});

test('after the setup Ctrl-C is left to Playwright, and SIGTERM still stops everything', async t => {
    const { run, exit, pid, sigint } = await start(t, 'ready');
    assert.equal(sigint, 0);
    run.kill('SIGTERM');
    assert.equal(await exit, 143);
    assert.ok(await untilGone(pid), 'the started process is still running');
});
