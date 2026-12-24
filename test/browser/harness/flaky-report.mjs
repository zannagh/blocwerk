/*
 * Reads Playwright's JSON report and prints a GitHub Actions `::warning::` for every flaky test (failed, then passed
 * on its retry), so a retry never hides one, and sets the step's output `found`, on which the job uploads the report.
 * It also counts the '[worker lost]' lines of harness/worker.mjs (WebKit lost the worker while a page loaded and the setup
 * reloaded it) in a `::notice::`: those tests pass at once, so only the count shows when it gets more frequent. A page
 * reloaded by its own guard ('[guard reload]' lines) is counted the same way, but without a sign of a crash of WebKit it
 * is a `::warning::`: that may be the app's fault. A '[member lost]' line (kiosk.mjs: the crash took the member a tablet
 * acted as, and the setup acted as them once more) is a `::notice::` too, and so is a '[page lost]' line (the same file: the
 * crash failed the opening of a page on the tablet, which was opened once more).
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
const guardAfterCrash = [];
const guardWithoutSign = [];
const memberLost = [];
const pageLost = [];
// These specs lose their worker, their member or their page on purpose.
const LOSE_ON_PURPOSE = ['harness-worker-lost.spec.mjs', 'harness-member-lost.spec.mjs', 'harness-page-lost.spec.mjs'];

const MARKERS = [
    ['[worker lost]', lost],
    ['[guard reload] after a crash', guardAfterCrash],
    ['[guard reload] no crash sign', guardWithoutSign],
    ['[member lost]', memberLost],
    ['[page lost]', pageLost]
];

const summary = list => `${list.reduce((sum, l) => sum + l.times, 0)} time(s) in ${list.length} test(s): ${list.map(l => l.at).join(', ')}`;

function count(test, marker) {
    const out = (test.results || []).flatMap(result => result.stdout || []).map(chunk => chunk.text || '').join('');
    return out.split(marker).length - 1;
}

function walk(suite, titles) {
    for (const spec of suite.specs || []) {
        for (const test of spec.tests || []) {
            for (const [marker, list] of LOSE_ON_PURPOSE.some(name => spec.file.endsWith(name)) ? [] : MARKERS) {
                const times = count(test, marker);
                if (times > 0) {
                    list.push({ at: `${spec.file}:${spec.line}`, times });
                }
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
    console.log(`::notice title=Worker lost in setup::${summary(lost)}`);
}
if (guardAfterCrash.length > 0) {
    console.log(`::notice title=Page reloaded by its guard after a crash of WebKit::${summary(guardAfterCrash)}`);
}
if (memberLost.length > 0) {
    console.log(`::notice title=Member on a tablet lost in a crash of WebKit::${summary(memberLost)}`);
}
if (pageLost.length > 0) {
    console.log(`::notice title=Page on a tablet lost in a crash of WebKit::${summary(pageLost)}`);
}
if (guardWithoutSign.length > 0) {
    console.log(`::warning title=Page reloaded by its guard WITHOUT a sign of a crash::${summary(guardWithoutSign)}`);
}
if (process.env.GITHUB_OUTPUT) {
    fs.appendFileSync(process.env.GITHUB_OUTPUT, `found=${flaky.length > 0}\n`);
}
console.log(`${flaky.length} flaky test(s)`);
