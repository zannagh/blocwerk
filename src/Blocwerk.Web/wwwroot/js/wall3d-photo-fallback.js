// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

// The photo-real controller of a view that has both the wall's scan mesh and its splat (wall3d.js): the mesh first
// (wall3d-mesh.js); when it cannot be loaded or drawn, the splat (wall3d-splat.js) from then on. Same surface as either,
// so the mode switch, overlay and render loop do not know there are two.

/** `first` (the mesh) with `second` (the splat, or null) behind it. */
export function withFallback(first, second) {
    let current = first;
    let levelListener = null;

    function fallBack(err) {
        if (current !== first || !second) return false;
        console.warn('wall3d: the scan mesh could not be shown; the splat stands in', err);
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
        async setActive(on) {
            if (!on || current !== first) return current.setActive(on);
            try {
                await first.setActive(true);
            } catch (err) {
                if (!fallBack(err)) throw err;
                await second.setActive(true);
            }
        },
        cancel: () => current.cancel(),
        frame: (...args) => current.frame(...args),
        interact: (...args) => current.interact(...args),
        setDetail: (...args) => current.setDetail(...args),
        contextLost: (...args) => current.contextLost(...args),
        contextRestored: (...args) => current.contextRestored(...args),
        retrySimple: (...args) => current.retrySimple(...args),
        fail(...args) {
            const failed = current;
            failed.fail(...args);
            fallBack(args[0]);   // the next switch to photo-real tries the splat
        },
        dispose() {
            first.dispose();
            second?.dispose();
        },
    };
}
