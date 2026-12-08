// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

// The photo-real controller of a view that has both the wall's scan mesh and its splat (wall3d-photo-pick.js): the
// mesh first (wall3d-mesh.js); when it cannot be loaded or drawn, it is freed and the splat (wall3d-splat.js) stands in
// from then on. Same surface as either, so the mode switch, overlay and render loop do not know there are two.

/** What the viewer is told when the mesh failed while drawn and the splat is offered next. */
export const MESH_FAILED = 'The scan view could not be shown on this device; Photo-real now uses the photo view.';

/** The same when the mesh could not be loaded and the splat shows instead. */
export const MESH_NOT_LOADED = 'The scan view could not be loaded; Photo-real now uses the photo view.';

class Cancelled extends Error {}

/**
 * `first` (the mesh) with `second` (the splat, or null) behind it. `cancelled()` makes the error a cancelled switch
 * throws (wall3d-splat-fetch.js's PhotoRealCancelledError), so a cancel during the mesh load is not undone by the splat.
 */
export function withFallback(first, second, { cancelled = () => new Cancelled() } = {}) {
    let current = first;
    let levelListener = null;
    let cancelledLoad = false;

    function fallBack(err) {
        if (current !== first || !second) return false;
        console.warn('wall3d: the scan mesh could not be shown; the splat stands in', err);
        first.dispose();
        current = second;
        if (levelListener) second.onLevel = levelListener;
        return true;
    }

    return {
        get available() { return first.available || !!second?.available; },
        get light() { return current.light; },
        get active() { return current.active; },
        get loaded() { return current.loaded; },
        get level() { return current.level; },
        get wantsFrames() { return current.wantsFrames; },
        get capped() { return current.capped; },
        get detail() { return current.detail; },
        get detailChoice() { return current.detailChoice; },
        get highLifts() { return current.highLifts; },
        set onLevel(fn) { levelListener = fn; current.onLevel = fn; },
        /** Returns the line to show when this switch gave up on the mesh and the splat shows instead. */
        async setActive(on) {
            if (!on || current !== first) return current.setActive(on);
            cancelledLoad = false;
            try {
                await first.setActive(true);
            } catch (err) {
                // A cancelled load says nothing about the mesh: it stays first.
                if (err.constructor === cancelled().constructor || !fallBack(err)) throw err;
                if (cancelledLoad) throw cancelled();
                await second.setActive(true);
                return MESH_NOT_LOADED;
            }
        },
        cancel() {
            cancelledLoad = true;
            current.cancel();
        },
        frame: (...args) => current.frame(...args),
        interact: (...args) => current.interact(...args),
        setDetail: (...args) => current.setDetail(...args),
        contextLost: (...args) => current.contextLost(...args),
        contextRestored: (...args) => current.contextRestored(...args),
        retrySimple: (...args) => current.retrySimple(...args),
        /** Fails the scene drawn; returns the line to show instead of the usual one when the splat is offered next. */
        fail(...args) {
            current.fail(...args);
            return fallBack(args[0]) ? MESH_FAILED : null;
        },
        dispose() {
            current.dispose();
            if (current !== first) return;
            second?.dispose();
        },
    };
}
