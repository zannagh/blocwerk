/*
 * Reads Playwright's JSON report and prints a GitHub Actions `::warning::` for every flaky test (failed, then passed
 * on its retry), so a retry never hides one, and sets the step's output `found`, on which the job uploads the report.
 * It also counts the '[worker lost]' lines of harness/worker.mjs (WebKit lost the worker while a page loaded and the setup
 * reloaded it) in a `::notice::`: those tests pass at once, so only the count shows when it gets more frequent.
 * Exits 0 either way: a flaky test is a warning, not a failure.
 * Usage: node harness/flaky-report.mjs <results.json>
 */
import fs from 'node:fs';

const file = process.argv[2];
if (!file || !fs.existsSync(file)) {
    console.log(`no report at ${file}: nothing to annotate`);
    process.exit(0);
}

const flaky = [];
const lost = [];
// This spec loses its worker on purpose.
const LOSES_ITS_WORKER = 'harness-worker-lost.spec.mjs';

function workerLosses(test) {
    const out = (test.results || []).flatMap(result => result.stdout || []).map(chunk => chunk.text || '').join('');
    return out.split('[worker lost]').length - 1;
}

function walk(suite, titles) {
    for (const spec of suite.specs || []) {
        for (const test of spec.tests || []) {
            const losses = spec.file.endsWith(LOSES_ITS_WORKER) ? 0 : workerLosses(test);
            if (losses > 0) {
                lost.push({ at: `${spec.file}:${spec.line}`, losses });
            }
            if (test.status === 'flaky') {
                flaky.push({ file: spec.file, line: spec.line, title: [...titles, spec.title].join(' › '), project: test.projectName });
            }
        }
    }
    for (const child of suite.suites || []) {
        walk(child, child.title && !child.title.endsWith('.mjs') ? [...titles, child.title] : titles);
    }
}

const report = JSON.parse(fs.readFileSync(file, 'utf8'));
for (const suite of report.suites || []) {
    walk(suite, []);
}
for (const f of flaky) {
    console.log(`::warning file=test/browser/tests/${f.file},line=${f.line},title=Flaky browser test::[${f.project}] ${f.title} passed only on a retry`);
}
if (lost.length > 0) {
    const total = lost.reduce((sum, l) => sum + l.losses, 0);
    console.log(`::notice title=Worker lost in setup::${total} time(s) in ${lost.length} test(s): ${lost.map(l => l.at).join(', ')}`);
}
if (process.env.GITHUB_OUTPUT) {
    fs.appendFileSync(process.env.GITHUB_OUTPUT, `found=${flaky.length > 0}\n`);
}
console.log(`${flaky.length} flaky test(s)`);
