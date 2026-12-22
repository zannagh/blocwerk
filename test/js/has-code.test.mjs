// What CI counts as a code change (build/pr-has-code.sh for a pull request, build/push-has-code.sh for a push): docs
// alone build nothing, but Markdown under src/ is shipped by the app and read by tests (the community rules), so a
// change to it must build and test. Each case is one commit in a throwaway repository. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const build = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', 'build');
const CASES = [
    [['src/Blocwerk.Core/Legal/CommunityRules.md'], true, true],
    [['README.md'], false, false],
    [['docs/notes.md'], false, false],
    [['docs/openapi/blocwerk-v1.json'], true, true],
    [['README.md', 'src/Blocwerk.Web/Program.cs'], true, true],
    [['deploy/chart/values.yaml'], false, false],
    // A push builds an image only: other docs/ files and YAML change none, a workflow may.
    [['.github/workflows/main.yml'], true, true],
    [['docs/plan.txt'], false, true]
];

// A repository whose HEAD changes exactly `files` against its first parent.
function repoChanging(t, files) {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'bw-has-code-'));
    t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
    const git = (...args) => execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@test', '-c', 'commit.gpgsign=false', ...args], { cwd: dir });
    git('init', '-q');
    git('commit', '-q', '--allow-empty', '-m', 'base');
    for (const file of files) {
        fs.mkdirSync(path.join(dir, path.dirname(file)), { recursive: true });
        fs.writeFileSync(path.join(dir, file), 'changed\n');
    }
    git('add', '-A');
    git('commit', '-q', '-m', 'change');
    return dir;
}

const says = (script, dir, ...args) => execFileSync(path.join(build, script), ['HEAD', ...args], { cwd: dir, encoding: 'utf8' }).trim();

// The commit build/last-green-push.sh prints when `gh` answers `answer`.
function lastGreen(t, dir, answer, exit = 0) {
    const bin = fs.mkdtempSync(path.join(os.tmpdir(), 'bw-gh-'));
    t.after(() => fs.rmSync(bin, { recursive: true, force: true }));
    fs.writeFileSync(path.join(bin, 'gh'), `#!/bin/sh\necho '${answer}'\nexit ${exit}\n`, { mode: 0o755 });
    const env = { ...process.env, PATH: `${bin}:${process.env.PATH}`, GITHUB_REPOSITORY: 'o/r' };
    return execFileSync(path.join(build, 'last-green-push.sh'), ['main.yml'], { cwd: dir, encoding: 'utf8', env, stdio: ['ignore', 'pipe', 'ignore'] }).trim();
}

test('a push of docs right after code whose run it cancelled still builds that code', t => {
    const dir = repoChanging(t, ['src/Blocwerk.Web/Program.cs']);
    const git = (...args) => execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@test', '-c', 'commit.gpgsign=false', ...args], { cwd: dir, encoding: 'utf8' }).trim();
    const green = git('rev-parse', 'HEAD~1');
    fs.writeFileSync(path.join(dir, 'README.md'), 'docs\n');
    git('add', '-A');
    git('commit', '-q', '-m', 'docs');

    assert.equal(says('push-has-code.sh', dir), 'false');
    assert.equal(says('push-has-code.sh', dir, lastGreen(t, dir, green)), 'true');
    // The code's own run was green: nothing is left to build.
    assert.equal(says('push-has-code.sh', dir, lastGreen(t, dir, git('rev-parse', 'HEAD~1'))), 'false');
    // Unknown, not on this branch, or GitHub does not answer: build rather than miss something.
    for (const [answer, exit] of [['', 0], ['f'.repeat(40), 0], ['not a commit', 0], ['', 1]]) {
        assert.equal(says('push-has-code.sh', dir, lastGreen(t, dir, answer, exit)), 'true');
    }
});

for (const [files, pr, push] of CASES) {
    test(`a change of ${files.join(' and ')}: pull request ${pr}, push ${push}`, t => {
        const dir = repoChanging(t, files);
        assert.equal(says('pr-has-code.sh', dir), String(pr));
        assert.equal(says('push-has-code.sh', dir), String(push));
    });
}
