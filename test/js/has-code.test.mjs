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

const says = (script, dir) => execFileSync(path.join(build, script), ['HEAD'], { cwd: dir, encoding: 'utf8' }).trim();

for (const [files, pr, push] of CASES) {
    test(`a change of ${files.join(' and ')}: pull request ${pr}, push ${push}`, t => {
        const dir = repoChanging(t, files);
        assert.equal(says('pr-has-code.sh', dir), String(pr));
        assert.equal(says('push-has-code.sh', dir), String(push));
    });
}
