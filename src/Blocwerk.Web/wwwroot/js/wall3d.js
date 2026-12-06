// Opt-in 3D wall view. Loaded with JS.InvokeAsync<IJSObjectReference>("import", "/js/wall3d.js");
// `mount(container, view, options)` renders the Wall3DView payload (Blocwerk.Core.Geometry.View3D)
// into `container` and resolves to a handle whose `dispose()` frees every GPU resource. The payload is
// either the view or a reference to its cached view3d document (wall3d-doc.js), fetched first.
//
// The world frame is wall-geometry.json's: millimetres, z up. Rendering is on demand in every mode
// (wall3d-loop.js): a frame is drawn only while something moves or changes, and never while the page
// is hidden or the view off screen, so an idle view costs nothing.
//
// Nothing blocks the view, and the camera never moves closer for what is in its way: a facet, body block,
// cap or volume between the camera and the wall is ghosted or hidden (wall3d-ghost.js, wall3d-occlude.js,
// wall3d-clearance.js tests the sight lines) and the splat fades what is near the camera and the mats in
// the way (wall3d-splat-clip.js). The wall is
// a solid body (wall3d-body.js) the camera cannot enter or pass (wall3d-reach.js). Photo-real draws the
// hold outlines over the splat (wall3d-overlay.js); taps pick holds in every mode (wall3d-pick.js).
import * as THREE from '../lib/three/three.module.min.js';
import { OrbitControls } from '../lib/three/controls/OrbitControls.js';
import { buildFacets, buildMarkers, buildTextures } from './wall3d-scene.js';
import { buildHolds, buildSelection, OUTLINE_LIFT, placeSelection } from './wall3d-holds.js';
import { buildOutlines } from './wall3d-outlines.js';
import { buildGlow, OVERLAY_LAYER } from './wall3d-glow.js';
import { createFocus } from './wall3d-focus.js';
import { availableModes, createModeController, normalizeMode, PHOTO_REAL_FAILED, watchRenderFailures } from './wall3d-modes.js';
import { createTweener, presetPose, wallFrame } from './wall3d-camera.js';
import { buildOverlay, chromeInsets } from './wall3d-ui.js';
import { createPhotoReal } from './wall3d-splat.js';
import { createMeshReal, gltfMesh } from './wall3d-mesh.js';
import { scanMesh } from './wall3d-scan-mesh.js';
import { withFallback } from './wall3d-photo-fallback.js';
import { createPhotoLoader } from './wall3d-photos.js';
import { createFacetSides } from './wall3d-sides.js';
import { createPicker, screenPointOf } from './wall3d-pick.js';
import { buildSurroundings, disposeScene, ensureStylesheet, themeColor } from './wall3d-stage.js';
import { createGhosting } from './wall3d-ghost.js';
import { createOccluders } from './wall3d-occlude.js';
import { createPhotoOverlay } from './wall3d-overlay.js';
import { createSplatClip } from './wall3d-splat-clip.js';
import { buildVolumes } from './wall3d-volumes.js';
import { buildBody } from './wall3d-body.js';
import { createRenderLoop } from './wall3d-loop.js';
import { buildLocator, clampOrbit, poseFor } from './wall3d-locate.js';
import { createKeyboard } from './wall3d-keys.js';
import { resolveView } from './wall3d-doc.js';

/** Colours of a boulder's hold roles; the page passes BoulderHoldColors so they match the 2D views. */
const DEFAULT_ROLE_COLORS = { Start: '#4CAF50', Top: '#9C27B0', Hand: '#2196F3', Foot: '#FF9800', ColorFoot: '#FF9800' };
/** Orbit damping per frame; at the photo-real phone cap (30 fps) the same glide in real time. */
const DAMPING = 0.12;
const CAPPED_DAMPING = 1 - (1 - DAMPING) ** 2;

/** Prefix of the error `mount` throws when the model itself could not be drawn (not WebGL missing). */
export const MODEL_FAILED = 'wall3d-model:';

export async function mount(container, payload, options = {}) {
    // Before any WebGL context exists: a document that cannot be used throws DOC_FAILED and leaves nothing behind.
    const view = await resolveView(payload);
    container.classList.add('w3d-root');
    const renderer = new THREE.WebGLRenderer({ antialias: true, preserveDrawingBuffer: !!options.preserveDrawingBuffer });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    renderer.domElement.className = 'w3d-canvas';
    container.prepend(renderer.domElement);
    try {
        return build(container, renderer, view, options);
    } catch (err) {
        // Bad server data must not leave a live WebGL context (browsers cap them) or read as "no WebGL".
        console.error('wall3d: the model could not be drawn', err);
        renderer.dispose();
        renderer.forceContextLoss();
        container.replaceChildren();
        container.classList.remove('w3d-root');
        throw new Error(`${MODEL_FAILED} ${err?.message || err}`);
    }
}

function build(container, renderer, view, options) {
    const loadingCss = ensureStylesheet();
    const roleColors = { ...DEFAULT_ROLE_COLORS, ...(options.roleColors || {}) };
    const reducedMq = window.matchMedia('(prefers-reduced-motion: reduce)');
    const scene = new THREE.Scene();
    const camera = new THREE.PerspectiveCamera(50, 1, 20, 200000);
    camera.up.set(0, 0, 1);

    const sides = createFacetSides(view.facets);
    const facets = buildFacets(view, renderer);
    const holds = buildHolds(view, sides);
    // A highlighted boulder's holds are glowing outlines (wall3d-glow.js), like the boulder's photo.
    const boulder = view.boulderId ? holds.litHolds : [];
    const outlines = buildOutlines(view.boulderId ? [] : holds.litHolds, holds.dimHolds, holds.facets, OUTLINE_LIFT, sides);
    const glow = buildGlow(boulder, holds.facets, roleColors, sides);
    const selection = buildSelection();
    selection.layers.set(OVERLAY_LAYER);
    const photos = createPhotoLoader(() => request());   // the facet photos load on the first switch to Photos
    const textures = buildTextures(view, renderer, photos);
    const markers = buildMarkers(view, sides);
    const volumes = buildVolumes(view, renderer, textures, photos);   // plain: Schematic; photo: Photos (in `textures`)
    const body = buildBody(view);                             // solid in every mode, photo-real too
    const locator = buildLocator(view, options.highlight);       // "Show on wall": one marked spot
    if (locator) scene.add(locator.group);
    scene.add(body.group, facets.group, textures, markers, holds.lit, holds.dim, volumes.plain, outlines, glow, holds.pick, selection);
    const frame = wallFrame(view, facets.group, body);
    const ghosts = createGhosting({
        facets, textures, quads: frame.quads, sides,
        aims: frame.aims, bare: frame.bare, wall: new Set([frame.mainId]),
        wallQuads: frame.quads.filter(q => frame.holdFacets.has(q.id)),
    });
    const occluders = createOccluders({ body, volumes, facets: view.facets, sides, aims: frame.aims, wallId: frame.mainId });
    const clip = createSplatClip(frame.quads, frame.floorZ, view.recesses || []);
    const surroundings = buildSurroundings(scene, frame, themeColor(container, '--bg', '#f5f4f1'));

    const controls = new OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true;
    controls.dampingFactor = DAMPING;
    controls.screenSpacePanning = true;
    controls.minDistance = frame.reach.minDistance;
    controls.maxDistance = frame.radius * 8;
    controls.zoomToCursor = true;
    const tweener = createTweener(camera, controls, () => reducedMq.matches);

    let disposed = false;
    // The lightbulb's dim (wall3d-focus.js): only on a boulder's view that shows the lightbulb.
    const focus = createFocus({ renderer, enabled: !!options.boulderFocus && boulder.length > 0, request: () => request() });
    const loop = createRenderLoop({
        container, draw: tick,
        more: () => photo.wantsFrames,
        capped: () => photo.capped,
        onInteract: moving => photo.interact(moving),
    });
    const request = () => { if (!disposed) loop.request(); };

    // Photo-real mode swaps the modelled wall for the captured scene; the hold outlines and boulder
    // glow (wall3d-overlay.js), the selection and hold taps stay. The scene is the wall's scan mesh where the
    // viewer has one, with the splat standing in when the mesh cannot be shown (wall3d-photo-fallback.js); else the splat.
    // Experimental: a version imported from the scan pipeline brings a textured mesh instead of a splat.
    const meshLoad = view.scanMesh ? scanMesh(view, { maxTexture: renderer.capabilities.maxTextureSize })
        : view.meshUrl && !view.splatUrl ? gltfMesh(view.meshUrl) : null;
    const photoParts = [facets.group, textures, markers, holds.lit, holds.dim, volumes.plain, ...surroundings];
    const photoCtx = {
        renderer, scene, view, clip, body: view.splatMatrix?.length === 16 ? body : null,
        facetParts: photoParts,
        photoTextures: textures,
        onGiveUp: message => modeCtl.fail(message),
        onProgress: f => ui.say(f == null ? 'Loading the photo-real view…' : `Loading the photo-real view… ${Math.round(f * 100)}%`),
        request: () => request(),
    };
    const splat = !meshLoad || view.scanMesh ? createPhotoReal(photoCtx) : null;
    // A mesh is opaque and draws its own depth, so the plywood body behind the facets is hidden with them.
    const mesh = meshLoad ? createMeshReal({ ...photoCtx, load: meshLoad, facetParts: [...photoParts, body.group] }) : null;
    if (mesh && splat && !splat.available) splat.dispose();
    const photo = mesh ? withFallback(mesh, splat?.available ? splat : null) : splat;
    const modes = availableModes(view, photo.available);
    const ui = buildOverlay(container, view, {
        preset: name => goTo(name),
        reset: () => resetView(),
        closeCard: () => { ui.hideCard(); selection.visible = false; request(); },
        mode: name => modeCtl.set(name),
    }, modes, { hintOnce: !!options.hintOnce });
    const overlay = createPhotoOverlay({ root: container, outlines, glow, request: () => request(), photo });
    const modeCtl = createModeController({
        modes, photo, ui, request: () => request(), onMode: m => overlay.apply(m),
        parts: { textures, outlines, photos, slabs: [holds.lit, holds.dim, volumes.plain] },
    });
    const failures = watchRenderFailures(renderer, modeCtl, () => request(), photo);

    // The preset the camera still shows as framed; a drag clears it. While set, a resize (rotation,
    // the stylesheet landing, the page reflowing) re-frames it for the new stage.
    let framed = null;
    const framedPose = name => presetPose(name, frame, camera, chromeInsets(container, ui),
        { w: container.clientWidth, h: container.clientHeight });

    function goTo(name) {
        // The hint covers part of the stage; any camera move dismisses it.
        ui.hideHint();
        framed = name;
        tweener.to(framedPose(name));
        ui.setActive(name);
        loop.interact();
    }

    function resetView() {
        ui.hideCard();
        selection.visible = false;
        goTo('front');
    }

    function reframe() {
        if (!framed || tweener.active) return;
        const pose = framedPose(framed);
        camera.position.copy(pose.position);
        controls.target.copy(pose.target);
        controls.update();
    }

    /** Draws one frame; true while the camera still moves (a tween, orbit damping). */
    function tick(now) {
        controls.dampingFactor = photo.capped ? CAPPED_DAMPING : DAMPING;
        const tweening = tweener.step(now);
        const moving = frame.reach.step(camera, controls, tweening);   // controls.update(), then out of the wall
        camera.updateMatrixWorld();
        sides.update(camera);
        ghosts.update(camera.position, controls.target);
        occluders.update(camera.position, controls.target, ghosts.ids);
        if (photo.active) {
            clip.update(camera, controls.target, ghosts.ids);
        }
        // The selection halo draws over everything (no depth test), so it hides behind its facet.
        if (selection.userData.facet) selection.material.visible = sides.inFront(selection.userData.facet, camera.position);
        try {
            focus.render(scene, camera);
        } catch (err) {
            console.warn('wall3d: render failed', err);
            modeCtl.fail(PHOTO_REAL_FAILED, `render: ${err?.message || err}`);
        }
        const dist = camera.position.distanceTo(controls.target);
        const h = renderer.domElement.clientHeight;
        ui.setScale(h / (2 * dist * Math.tan(THREE.MathUtils.degToRad(camera.fov) / 2)));
        if (photo.active) photo.frame(now);
        return tweening || moving;
    }

    function resize() {
        const w = container.clientWidth || 1;
        const h = container.clientHeight || 1;
        renderer.setSize(w, h, false);
        camera.aspect = w / h;
        camera.updateProjectionMatrix();
        reframe();
        request();
    }

    // Picking: a tap on a hold (on the camera's side of the wall) opens its card; listeners
    // (handle.onPick, a future 3D boulder editor) get the pick: hold id + facet point.
    const pickListeners = new Set();
    const picker = createPicker({
        canvas: renderer.domElement, camera, holds, sides, walls: () => ghosts.occluders(),
        onDown: () => ui.hideHint(),
        onPick: pick => {
            placeSelection(selection, pick.hold, holds.facets.get(pick.facetId));
            ui.showHold(pick.hold);
            keyboard.sync(pick.hold);
            request();
            for (const listener of pickListeners) listener(pick);
        },
        onMiss: () => { selection.visible = false; ui.hideCard(); keyboard.sync(null); request(); },
    });
    // Keyboard: the stage takes focus; arrows / +- / Home move the camera, ] [ walk the holds (wall3d-keys.js).
    const showHold = (hold, card) => {
        placeSelection(selection, hold, holds.facets.get(hold.facetId));
        if (card) {
            ui.showHold(hold);
        }
        request();
    };
    const keyboard = createKeyboard({
        container, camera, controls, holds, picker, ui, frame, boulder: !!view.boulderId,
        moved: () => onStart(), reset: resetView,
        select: hold => showHold(hold, false), open: hold => showHold(hold, true),
        clear: () => { selection.visible = false; ui.hideCard(); request(); },
        reveal: hold => handle.focusHold(hold.id, 1500),
    });
    const onStart = () => { tweener.cancel(); ui.hideHint(); ui.setActive(null); framed = null; loop.interact(); };
    controls.addEventListener('start', onStart);
    controls.addEventListener('change', request);
    const ro = new ResizeObserver(resize);
    ro.observe(container);
    window.addEventListener('orientationchange', resize);

    framed = options.initialPreset || 'front';
    resize();
    ui.setActive(framed);
    // Until wall3d.css lands the overlay has no layout, so the chrome measured above was wrong.
    loadingCss?.addEventListener('load', () => { if (!disposed) resize(); }, { once: true });
    const startMode = normalizeMode(options.initialMode);
    modeCtl.set(startMode && modes.includes(startMode) && startMode !== 'photoreal' ? startMode : 'schematic');
    if (startMode === 'photoreal') modeCtl.set('photoreal');
    const restore = options.restore;
    if (restore?.position && restore?.target) {
        // A live refresh of the same wall (new holds, another model): the viewer keeps where it looked and its mode.
        framed = null;
        ui.setActive(null);
        camera.position.fromArray(restore.position);
        controls.target.fromArray(restore.target);
        controls.update();
        if (restore.mode) modeCtl.set(restore.mode);
    } else if (locator) {
        framed = null;
        ui.setActive(null);
        if (options.orbit) {
            // The volume inset (hybrid zoom): start AT the pose, closer than "Show on wall", then pin the orbit.
            if (options.orbit.frontDistance) locator.distance = options.orbit.frontDistance;
            const pose = poseFor(locator, frame.floorZ);
            camera.position.copy(pose.position);
            controls.target.copy(pose.target);
            clampOrbit(controls, camera, locator, options.orbit);
            controls.update();
        } else {
            tweener.to(poseFor(locator, frame.floorZ));
        }
        loop.interact();
    }
    request();

    // A hold seen on two overlapping panels is drawn once; either panel's id resolves to it.
    const holdById = id => holds.all.find(h => h.id === id || (h.duplicateIds && h.duplicateIds.includes(id)));

    const handle = {
        view,
        preset: goTo,
        /** Switches the view mode ('schematic' | 'photos' | 'photoreal'); resolves when it shows. */
        mode: name => modeCtl.set(name),
        /** Turns the photo-real (splat) mode on or off; resolves when it shows. */
        photoReal: on => modeCtl.set(on ? 'photoreal' : 'schematic'),
        /** Camera pose (tests, probes). */
        pose: () => ({ position: camera.position.toArray(), target: controls.target.toArray() }),
        /** What a remount of the same wall carries over (`options.restore`): the camera pose and the mode. */
        state: () => ({ position: camera.position.toArray(), target: controls.target.toArray(), mode: modeCtl.mode }),
        /** Scene statistics for the screenshot harness / perf checks. */
        stats: () => ({
            holds: holds.all.length, drawCalls: renderer.info.render.calls, triangles: renderer.info.render.triangles,
            occluded: occluders.state, ghosted: ghosts.ids, splat: photo.level, pixelRatio: renderer.getPixelRatio(), frames: loop.frames, paused: loop.paused, running: loop.running,
        }),
        /** Renders synchronously (used by the screenshot harness). */
        renderNow() { tweener.step(performance.now() + 1e6); controls.update(); loop.drawNow(performance.now()); },
        /** With a highlighted spot: glides to look straight at it, or (`under`) up at its underside. */
        lookAtSpot(under) {
            if (!locator) return;
            tweener.to(poseFor({ ...locator, under: !!under }, frame.floorZ));
            loop.interact();
        },
        /** Looks straight at one hold from `distanceMm` out along its facet normal (close-ups). */
        focusHold(id, distanceMm = 900) {
            const hold = holdById(id);
            const f = hold && holds.facets.get(hold.facetId);
            if (!f) return;
            const target = new THREE.Vector3(...f.origin).addScaledVector(new THREE.Vector3(...f.u), hold.planeA)
                .addScaledVector(new THREE.Vector3(...f.v), hold.planeB);
            tweener.to({ target, position: target.clone().addScaledVector(new THREE.Vector3(...f.normal), distanceMm) });
            loop.interact();
        },
        /** The hold pick at a client point ({ holdId, hold, facetId, point, plane } or null); no side effects. */
        pickAt: (clientX, clientY) => picker.pickAt(clientX, clientY),
        onFacetTap: listener => picker.onFacetTap(listener), // listener(facetId | null) on every tap: the model corrections
        /** Calls `listener(pick)` on every hold tap; returns the unsubscribe function. */
        onPick(listener) {
            pickListeners.add(listener);
            return () => pickListeners.delete(listener);
        },
        /** Client coordinates of a hold's centre (tests, tutorials); null when it is off screen. */
        holdScreenPoint(id) {
            const hold = holdById(id);
            return hold ? screenPointOf(hold, holds.facets.get(hold.facetId), camera, renderer.domElement) : null;
        },
        /** Puts the camera at `position` looking at `target` ([x, y, z] mm): free orbit, no preset. */
        lookFrom(position, target) {
            onStart();
            tweener.to({ position: new THREE.Vector3(...position), target: new THREE.Vector3(...target) });
            loop.interact();
        },
        selectHold(id) {
            const hold = holdById(id);
            if (!hold) return;
            placeSelection(selection, hold, holds.facets.get(hold.facetId));
            ui.showHold(hold);
            request();
        },
        dispose() {
            if (disposed) return;
            disposed = true;
            loop.dispose();
            ro.disconnect();
            window.removeEventListener('orientationchange', resize);
            picker.dispose();
            keyboard.dispose();
            pickListeners.clear();
            overlay.dispose();
            focus.dispose();
            ghosts.dispose();
            occluders.dispose();
            failures.dispose();
            controls.removeEventListener('start', onStart);
            controls.removeEventListener('change', request);
            controls.dispose();
            photo.dispose();
            disposeScene(scene);
            renderer.dispose();
            renderer.forceContextLoss();
            container.replaceChildren();
            container.classList.remove('w3d-root');
            delete container.__wall3d;
        },
    };
    container.__wall3d = handle;           // for the screenshot / perf scripts
    return handle;
}
