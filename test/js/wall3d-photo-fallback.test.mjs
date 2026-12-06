// wall3d-photo-fallback.js: a member's 3D view has the scan mesh and the splat; photo-real shows the mesh, and the
// splat when the mesh cannot be loaded or drawn. Run by `node --test test/js/`.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { withFallback } from '../../src/Blocwerk.Web/wwwroot/js/wall3d-photo-fallback.js';

/** A stand-in photo-real controller; `fails` makes setActive(true) throw. */
function fake(name, fails = false) {
    const c = {
        name, active: false, available: true, disposed: false, failed: false, levelListener: null,
        async setActive(on) {
            if (on && fails) throw new Error(`${name} failed`);
            c.active = on;
        },
        fail() { c.failed = true; c.active = false; },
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
    await photo.setActive(true);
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

test('a mesh that fails while drawn leaves the splat for the next switch; dispose frees both', async () => {
    const mesh = fake('mesh'), splat = fake('splat');
    const photo = withFallback(mesh, splat);
    await photo.setActive(true);
    photo.fail('render');
    assert.equal(mesh.failed, true);
    await photo.setActive(true);
    assert.equal(splat.active, true);
    photo.dispose();
    assert.ok(mesh.disposed && splat.disposed);
});
