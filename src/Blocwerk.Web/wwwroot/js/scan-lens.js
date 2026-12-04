// The 3D side of the photo magnifier: draws the scan mesh around one spot of a panel photo, seen at first exactly as the
// photo's camera sees it, then tilted around the spot. Loaded by scan-lens-hook.js on the first press.
import * as THREE from '../lib/three/three.module.min.js';
import { chunksNear, findSpot, lensAllowed, photoRay, pixelToCamera, readChunk } from './scan-lens-math.js';

const RADIUS_MM = 400;      // how much of the mesh around the spot is shown
const MAX_PIECES = 48;      // pieces kept in memory
const MAX_TILT = 1.0;       // radians
const SMALL_TEXTURE = 2048; // longest side of the texture on a phone
const NEAR = 50, FAR = 20000;

export function createScanLens({ view, panel, fileUrl, fetchFile = url => fetch(url, { credentials: 'same-origin' }) }) {
    const canvas = document.createElement('canvas');
    canvas.className = 'bw-scan-lens';
    const renderer = new THREE.WebGLRenderer({ canvas, alpha: true, antialias: true });
    renderer.setPixelRatio(Math.min(2, window.devicePixelRatio || 1));
    const scene = new THREE.Scene(), camera = new THREE.PerspectiveCamera();
    const group = new THREE.Group();
    scene.add(group);
    const pieces = new Map();
    let material = null, spot = null, disposed = false;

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

    /** Stands where the photo was taken and shows the `span` photo pixels around (px, py). */
    function aim(px, py, span) {
        const r = panel.camera.r, half = span / 2 / panel.camera.f;
        const [x, y] = pixelToCamera(panel.camera, px, py);
        // OpenCV axes to three.js axes: y up and the camera looking along -z.
        camera.matrixAutoUpdate = false;
        camera.matrix.set(
            r[0], -r[3], -r[6], 0, r[1], -r[4], -r[7], 0, r[2], -r[5], -r[8], 0, 0, 0, 0, 1);
        camera.matrix.setPosition(...photoRay(panel.camera, px, py).origin);
        camera.matrixWorldNeedsUpdate = true;
        camera.projectionMatrix.makePerspective((x - half) * NEAR, (x + half) * NEAR, (half - y) * NEAR, (-half - y) * NEAR, NEAR, FAR);
        camera.projectionMatrixInverse.copy(camera.projectionMatrix).invert();
    }

    function tilt(aroundUp, aroundRight) {
        if (!spot) {
            return;
        }

        const clamp = v => Math.max(-MAX_TILT, Math.min(MAX_TILT, v)), r = panel.camera.r;
        const up = new THREE.Vector3(-r[3], -r[4], -r[5]), right = new THREE.Vector3(r[0], r[1], r[2]);
        const centre = new THREE.Vector3(...spot);
        const turn = new THREE.Quaternion().setFromAxisAngle(right, clamp(aroundRight))
            .multiply(new THREE.Quaternion().setFromAxisAngle(up, clamp(aroundUp)));
        group.quaternion.copy(turn);
        group.position.copy(centre).sub(centre.clone().applyQuaternion(turn));
        renderer.render(scene, camera);
    }

    return {
        canvas,
        tilt,
        /** Shows the mesh at the photo pixel; false when there is none or it fits the photo badly. `current()` false: given up. */
        async show({ px, py, span, size, current }) {
            if (!lensAllowed(panel.camera.faces, px, py, span)) {
                return false;
            }

            const found = await findSpot(photoRay(panel.camera, px, py), view.mesh.chunks, load);
            if (!found || disposed || !current()) {
                return false;
            }

            const [loaded, ready] = await Promise.all([
                Promise.all(chunksNear(found, view.mesh.chunks, RADIUS_MM).map(load)),
                material ?? loadMaterial(),
            ]);
            if (disposed || !current()) {
                return false;
            }

            material = ready;
            empty();
            loaded.forEach(piece => group.add(meshOf(piece)));
            spot = found;
            renderer.setSize(size, size, false);
            aim(px, py, span);
            tilt(0, 0);
            return true;
        },
        dispose() {
            disposed = true;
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
