// wall3d-photo-fallback.js: a member's 3D view has the scan mesh and the splat; photo-real shows the mesh, and the
// splat when the mesh cannot be loaded or drawn. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { MESH_FAILED, MESH_NOT_LOADED, withFallback } from '../../src/Blocwerk.Web/wwwroot/js/wall3d-photo-fallback.js';

/** A stand-in photo-real controller; `fails` makes setActive(true) throw. */
function fake(name, fails = false) {
    const c = {
        name, active: false, cancels: 0, available: true, disposed: false, failed: false, levelListener: null,
        async setActive(on) {
            if (on && fails) throw new Error(`${name} failed`);
            c.active = on;
        },
        fail() { c.failed = true; c.active = false; },
        cancel() { c.cancels++; },
        dispose() { c.disposed = true; },
        set onLevel(fn) { c.levelListener = fn; },
    };
    return c;
}

test('the mesh shows when it loads; the splat stays unused', async () => {
    const mesh = fake('mesh'), splat = fake('splat');
    const photo = withFallback(mesh, splat);
    await photo.setActive(true);
    assert.equal(mesh.active, true);
    assert.equal(splat.active, false);
    assert.equal(photo.active, true);
});

test('a mesh that fails to load gives way to the splat', async () => {
    const mesh = fake('mesh', true), splat = fake('splat');
    const listener = () => {};
    const photo = withFallback(mesh, splat);
    photo.onLevel = listener;
    assert.equal(await photo.setActive(true), MESH_NOT_LOADED);
    assert.equal(splat.active, true);
    assert.equal(photo.active, true);
    assert.equal(splat.levelListener, listener);
    await photo.setActive(false);
    assert.equal(splat.active, false);
});

test('without a splat a failing mesh fails photo-real as before', async () => {
    const photo = withFallback(fake('mesh', true), null);
    await assert.rejects(photo.setActive(true), /mesh failed/);
});

test('a mesh that fails while drawn is freed, names its own line, and leaves the splat for the next switch', async () => {
    const mesh = fake('mesh'), splat = fake('splat');
    const photo = withFallback(mesh, splat);
    await photo.setActive(true);
    assert.equal(photo.fail('render'), MESH_FAILED);
    assert.equal(mesh.failed, true);
    assert.equal(mesh.disposed, true);
    await photo.setActive(true);
    assert.equal(splat.active, true);
    assert.equal(photo.fail('again'), null);
    photo.dispose();
    assert.equal(splat.disposed, true);
});

test('a mesh that fails to load is freed before the splat starts', async () => {
    const mesh = fake('mesh', true), splat = fake('splat');
    await withFallback(mesh, splat).setActive(true);
    assert.equal(mesh.disposed, true);
});

test('a cancel during the mesh load sticks: a failing mesh then starts no splat, and a later cancel reaches the splat', async () => {
    let fail;
    const mesh = fake('mesh');
    mesh.setActive = () => new Promise((_, reject) => { fail = reject; });
    const splat = fake('splat');
    class Cancelled extends Error {}
    const photo = withFallback(mesh, splat, { cancelled: () => new Cancelled() });
    const switching = photo.setActive(true);
    photo.cancel();
    assert.equal(mesh.cancels, 1);
    fail(new Error('mesh failed'));
    await assert.rejects(switching, Cancelled);
    assert.equal(splat.active, false);
    photo.cancel();
    assert.equal(splat.cancels, 1);
});

test('a mesh load cancelled by the mesh itself keeps the mesh for the next switch', async () => {
    class Cancelled extends Error {}
    const mesh = fake('mesh'), splat = fake('splat');
    mesh.setActive = async () => { throw new Cancelled(); };
    const photo = withFallback(mesh, splat, { cancelled: () => new Cancelled() });
    await assert.rejects(photo.setActive(true), Cancelled);
    assert.equal(mesh.disposed, false);
    assert.equal(splat.active, false);
});
