// The 3D side of the photo magnifier: draws the scan mesh around one spot of a panel photo, seen at first exactly as the
// photo's camera sees it, then tilted around the spot, as far as scan-lens-view.js allows. On a boulder page the
// boulder's marked holds are drawn over it (scan-lens-marks.js) and tilt with it. Loaded by scan-lens-hook.js on the
// first press.
import * as THREE from '../lib/three/three.module.min.js';
import { chunksNear, findSpot, lensAllowed, photoRay, pixelToCamera, readChunk } from './scan-lens-math.js';
import { drawMarks, marksNear, placeMarks } from './scan-lens-marks.js';
import { FRAME_REACH, clampView } from './scan-lens-view.js';
import { segmentHoles, segmentRim, wallNormal } from './scan-lens-wall.js';

const RADIUS_MM = 400;      // how much of the mesh around the spot is shown
const MAX_PIECES = 48;      // pieces kept in memory
const SMALL_TEXTURE = 2048; // longest side of the texture on a phone
const NEAR = 50, FAR = 20000;
const MARK_REACH = 1.5;     // marks this many lens widths around the spot are drawn (more come into view when tilted)

export function createScanLens({ view, panel, fileUrl, fetchFile = url => fetch(url, { credentials: 'same-origin' }) }) {
    // The page shows `canvas`: the 3D picture, rendered off the page, with the marks drawn over it.
    const canvas = document.createElement('canvas');
    canvas.className = 'bw-scan-lens';
    const picture = document.createElement('canvas'), ratio = Math.min(2, window.devicePixelRatio || 1);
    // No preserveDrawingBuffer: the picture is copied onto `canvas` in the same frame it is rendered.
    const renderer = new THREE.WebGLRenderer({ canvas: picture, alpha: true, antialias: true });
    renderer.setPixelRatio(ratio);
    const scene = new THREE.Scene(), camera = new THREE.PerspectiveCamera();
    const group = new THREE.Group();
    scene.add(group);
    const pieces = new Map();
    const hits = new Map(); // mesh points of mark outlines found so far (scan-lens-marks.js)
    const misses = new Set(); // and the ones that met no mesh, per set of pieces
    // `limits` is what clampView reads about the spot being shown; `turn` is where the finger asks to be, `turned`
    // where the picture is.
    let material = null, limits = null, disposed = false, marks = [], unit = 1;
    let frame = 0, turn = [0, 0], turned = [0, 0], zoom = 1;

    async function get(sha) {
        const response = await fetchFile(fileUrl(sha));
        if (!response.ok) {
            throw new Error('the server answered ' + response.status);
        }

        return response;
    }

    function load(chunk) {
        let piece = pieces.get(chunk.sha);
        pieces.delete(chunk.sha);
        piece ??= get(chunk.sha).then(r => r.arrayBuffer()).then(readChunk);
        pieces.set(chunk.sha, piece); // newest last
        piece.catch(() => pieces.delete(chunk.sha));
        if (pieces.size > MAX_PIECES) {
            pieces.delete(pieces.keys().next().value);
        }

        return piece;
    }

    async function loadMaterial() {
        const blob = await get(view.mesh.texture).then(r => r.blob());
        const longest = Math.max(view.mesh.textureWidth, view.mesh.textureHeight);
        const scale = matchMedia('(pointer: coarse)').matches ? Math.min(1, SMALL_TEXTURE / longest) : 1;
        const bitmap = await createImageBitmap(blob, {
            resizeWidth: Math.round(view.mesh.textureWidth * scale),
            resizeHeight: Math.round(view.mesh.textureHeight * scale),
        });
        const map = new THREE.Texture(bitmap);
        map.flipY = false;
        map.colorSpace = THREE.SRGBColorSpace;
        map.needsUpdate = true;
        return new THREE.MeshBasicMaterial({ map, side: THREE.DoubleSide });
    }

    function meshOf(piece) {
        const geometry = new THREE.BufferGeometry();
        geometry.setAttribute('position', new THREE.BufferAttribute(piece.positions, 3));
        geometry.setAttribute('uv', new THREE.BufferAttribute(piece.uvs, 2, true));
        geometry.setIndex(new THREE.BufferAttribute(piece.index, 1));
        const mesh = new THREE.Mesh(geometry, material);
        mesh.frustumCulled = false;
        return mesh;
    }

    function empty() {
        group.children.slice().forEach(mesh => {
            mesh.geometry.dispose();
            group.remove(mesh);
        });
    }

    /** Stands where the photo was taken and shows the `span` photo pixels around (px, py), `zoom` times closer. */
    function aim(px, py) {
        const r = panel.camera.r;
        // OpenCV axes to three.js axes: y up and the camera looking along -z.
        camera.matrixAutoUpdate = false;
        camera.matrix.set(
            r[0], -r[3], -r[6], 0, r[1], -r[4], -r[7], 0, r[2], -r[5], -r[8], 0, 0, 0, 0, 1);
        camera.matrix.setPosition(...photoRay(panel.camera, px, py).origin);
        camera.matrixWorldNeedsUpdate = true;
    }

    function frustum() {
        const [x, y] = limits.centre, half = limits.half / zoom;
        camera.projectionMatrix.makePerspective((x - half) * NEAR, (x + half) * NEAR, (half - y) * NEAR, (-half - y) * NEAR, NEAR, FAR);
        camera.projectionMatrixInverse.copy(camera.projectionMatrix).invert();
    }

    /** What limits the view of the spot: which way the wall faces there, how far the loaded mesh reaches, its holes. */
    function limitsAt(spot, px, py, span, loaded) {
        const origin = photoRay(panel.camera, px, py).origin;
        const normal = wallNormal({ faces: panel.camera.faces, px, py, pieces: loaded, spot, origin, radius: RADIUS_MM });
        return {
            camera: panel.camera, origin, spot, normal,
            rim: segmentRim(loaded, spot, normal, RADIUS_MM), holes: segmentHoles(loaded, spot, normal, RADIUS_MM),
            centre: pixelToCamera(panel.camera, px, py), half: span / 2 / panel.camera.f,
        };
    }

    /** A new picture starts unturned, and a frame still waiting from the last one is not drawn. */
    function untilt() {
        cancelAnimationFrame(frame);
        frame = 0;
        turn = [0, 0];
        turned = [0, 0];
    }

    /** Tilts the picture; a finger moves faster than frames come, so it is drawn once per frame, with the last turn. */
    function tilt(aroundUp, aroundRight) {
        turn = [aroundUp, aroundRight];
        redraw();
    }

    function redraw() {
        if (limits && !frame) {
            frame = requestAnimationFrame(() => {
                frame = 0;
                if (!disposed) {
                    draw(turn);
                }
            });
        }
    }

    function draw(wanted) {
        if (!limits) {
            return;
        }

        const allowed = clampView(limits, wanted, turned, FRAME_REACH), r = panel.camera.r;
        turned = allowed.turn;
        const up = new THREE.Vector3(-r[3], -r[4], -r[5]), right = new THREE.Vector3(r[0], r[1], r[2]);
        const centre = new THREE.Vector3(...limits.spot);
        const rotation = new THREE.Quaternion().setFromAxisAngle(right, allowed.turn[1])
            .multiply(new THREE.Quaternion().setFromAxisAngle(up, allowed.turn[0]));
        group.quaternion.copy(rotation);
        group.position.copy(centre).sub(centre.clone().applyQuaternion(rotation));
        zoom = allowed.zoom;
        frustum();
        renderer.render(scene, camera);
        paint();
        if (allowed.more) {
            redraw();
        }
    }

    /** The 3D picture onto the page's canvas, and the marks over it. */
    function paint() {
        const ctx = canvas.getContext('2d'), size = canvas.width / ratio, at = new THREE.Vector3();
        ctx.setTransform(1, 0, 0, 1, 0, 0);
        ctx.clearRect(0, 0, canvas.width, canvas.height);
        ctx.drawImage(picture, 0, 0, canvas.width, canvas.height);
        ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
        drawMarks(ctx, marks, point => {
            at.set(point[0], point[1], point[2]).applyMatrix4(group.matrixWorld).project(camera);
            return at.z > 1 ? null : [(at.x + 1) / 2 * size, (1 - at.y) / 2 * size];
        }, unit * zoom);
    }

    return {
        canvas,
        tilt,
        /**
         * Shows the mesh at the photo pixel; false when there is none or it fits the photo badly. `current()` false: given
         * up. `marks` (photo pixels, scan-lens-marks.js) are drawn over it; `unit` is the lens pixels of one overlay unit.
         */
        async show({ px, py, span, size, current, marks: wanted = [], unit: overlayUnit = 1 }) {
            if (!lensAllowed(panel.camera.faces, px, py, span)) {
                return false;
            }

            const found = await findSpot(photoRay(panel.camera, px, py), view.mesh.chunks, load);
            if (!found || disposed || !current()) {
                return false;
            }

            const near = chunksNear(found, view.mesh.chunks, RADIUS_MM);
            const [loaded, ready] = await Promise.all([Promise.all(near.map(load)), material ?? loadMaterial()]);
            if (disposed || !current()) {
                return false;
            }

            material = ready;
            empty();
            loaded.forEach(piece => group.add(meshOf(piece)));
            untilt();
            limits = limitsAt(found, px, py, span, loaded);
            marks = placeMarks(
                marksNear(wanted, px, py, span * MARK_REACH),
                panel.camera,
                near.map((chunk, i) => ({ chunk, piece: loaded[i] })),
                found,
                hits,
                misses);
            unit = overlayUnit;
            renderer.setSize(size, size, false);
            canvas.width = canvas.height = Math.round(size * ratio);
            aim(px, py);
            draw([0, 0]);
            return true;
        },
        dispose() {
            disposed = true;
            cancelAnimationFrame(frame);
            hits.clear();
            misses.clear();
            empty();
            material?.map?.image?.close?.();
            material?.map?.dispose();
            material?.dispose();
            renderer.dispose();
            renderer.forceContextLoss();
            pieces.clear();
        },
    };
}
