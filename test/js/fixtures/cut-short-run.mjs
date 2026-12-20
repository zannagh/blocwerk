// A stand-in for the browser harness's setup: starts a child that would outlive it, guards the run as
// test/browser/harness/environment.mjs does, prints the child's pid and then does what the test asks.
import { spawn } from 'node:child_process';
import { guardRun } from '../../browser/harness/cut-short.mjs';

const mode = process.argv[2];
const child = spawn(process.execPath, ['-e', 'setInterval(() => {}, 1000)'], { stdio: 'ignore' });
const gone = new Promise(resolve => child.on('exit', resolve));
const stop = async () => {
    child.kill('SIGKILL');
    await gone;
};
// 'early': the signal comes while the setup has started something its teardown does not know yet (the harness's
// Postgres container during its wait): the teardown stops nothing and releases the guard, as the harness's does.
const early = async () => guard.release();
const guard = guardRun(mode === 'early' ? early : stop, () => child.kill('SIGKILL'));
if (mode === 'ready') {
    guard.ready();
}
console.log(JSON.stringify({ pid: child.pid, sigint: process.listenerCount('SIGINT') }));
if (mode === 'exit') {
    process.exit(3);
}
setInterval(() => {}, 1000);
