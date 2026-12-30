// What stops a full release: an app API version without its snapshot in blocwerk-contracts (build/check-api-snapshot.sh),
// and that the release's first job asks, before anything is built. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const read = file => fs.readFileSync(path.join(repo, file), 'utf8');
const version = /const string Version = "([0-9.]+)"/.exec(read('src/Blocwerk.Web/AppApiContract.cs'))[1];

// The script's answer when blocwerk-contracts holds exactly the snapshots of `versions`.
function check(t, versions) {
    const contracts = fs.mkdtempSync(path.join(os.tmpdir(), 'bw-contracts-'));
    t.after(() => fs.rmSync(contracts, { recursive: true, force: true }));
    fs.mkdirSync(path.join(contracts, 'openapi', 'app-api'), { recursive: true });
    for (const v of versions) {
        fs.writeFileSync(path.join(contracts, 'openapi', 'app-api', `app-api-${v}.json`), '{}');
    }
    return spawnSync(path.join(repo, 'build', 'check-api-snapshot.sh'), {
        encoding: 'utf8',
        env: { ...process.env, BLOCWERK_CONTRACTS_DIR: contracts }
    });
}

test('a published version passes', t => {
    const { status, stdout } = check(t, ['0.0.1', version]);
    assert.equal(status, 0);
    assert.match(stdout, /is published/);
});

test('a version without a snapshot fails and names the version and the file to add', t => {
    const { status, stderr } = check(t, ['0.0.1']);
    assert.equal(status, 1);
    assert.ok(stderr.includes(`app API ${version}`), stderr);
    assert.ok(stderr.includes(`openapi/app-api/app-api-${version}.json`), stderr);
});

test('a full release asks in the job every other one waits for, before anything else', () => {
    const jobs = read('.github/workflows/main.yml').split(/^ {2}(?=[a-z-]+:$)/m);
    const first = jobs.find(job => job.startsWith('determine-jobs:'));
    const steps = first.split(/^ {6}(?=- )/m).slice(1);
    assert.match(steps[0], /actions\/checkout/);
    assert.match(steps[1], /if: github\.event_name == 'release' && !github\.event\.release\.prerelease\n/);
    assert.match(steps[1], /run: build\/check-api-snapshot\.sh\n/);
    for (const name of ['build', 'core-tests', 'postgres-tests', 'image', 'upload-to-release', 'publish-chart']) {
        const job = jobs.find(j => j.startsWith(`${name}:`));
        assert.match(job, /^ {4}needs: \[.*\bdetermine-jobs\b.*\]$/m, name);
    }
});
