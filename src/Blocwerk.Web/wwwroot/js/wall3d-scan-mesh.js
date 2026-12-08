// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

// The wall's scan mesh for the photo-real mode (wall3d-mesh.js): the pieces (BWM1, scan-lens-math.js) and the one
// texture of view.scanMesh, each read at /api/walls/{wallId}/a/{sha} as the photo magnifier reads them, so the device
// cache serves them once seen. The pieces are joined into one geometry: a single draw call for the whole wall.
import * as THREE from '../lib/three/three.module.min.js';
import { readChunk } from './scan-lens-math.js';

/** Pieces fetched at once. */
const PARALLEL = 6;
/** Longest texture side on a phone or tablet (a coarse pointer), as in the magnifier. */
const SMALL_TEXTURE = 2048;

/** The URL of one of the mesh's files. */
export function scanMeshUrl(view, sha) {
    return `/api/walls/${view.wallId}/a/${sha}`;
}

/** Every file the mesh draws: its pieces, then its texture. */
export function scanMeshUrls(view) {
    const mesh = view.scanMesh;
    return mesh ? mesh.chunks.map(c => scanMeshUrl(view, c.sha)).concat(scanMeshUrl(view, mesh.texture)) : [];
}

/** The pieces joined: positions (mm), normalised uvs and a 32-bit index. */
export function joinPieces(pieces) {
    const vertices = pieces.reduce((n, p) => n + p.positions.length / 3, 0);
    const indices = pieces.reduce((n, p) => n + p.index.length, 0);
    const positions = new Float32Array(vertices * 3), uvs = new Uint16Array(vertices * 2), index = new Uint32Array(indices);
    let v = 0, i = 0;
    for (const piece of pieces) {
        positions.set(piece.positions, v * 3);
        uvs.set(piece.uvs, v * 2);
        for (let k = 0; k < piece.index.length; k++) index[i + k] = piece.index[k] + v;
        v += piece.positions.length / 3;
        i += piece.index.length;
    }
    return { positions, uvs, index };
}

async function fetchOk(fetchFile, url, signal) {
    const response = await fetchFile(url, signal);
    if (!response.ok) throw new Error(`the server answered ${response.status} for a scan mesh file`);
    return response;
}

/** Every piece, PARALLEL at a time, in the document's order; `onBytes(n)` after each. Stops once `signal` aborts. */
async function loadPieces(view, fetchFile, signal, onBytes) {
    const chunks = view.scanMesh.chunks, pieces = new Array(chunks.length);
    let next = 0;
    async function worker() {
        while (next < chunks.length && !signal.aborted) {
            const at = next++;
            const buffer = await (await fetchOk(fetchFile, scanMeshUrl(view, chunks[at].sha), signal)).arrayBuffer();
            pieces[at] = readChunk(buffer);
            onBytes(buffer.byteLength);
        }
    }
    await Promise.all(Array.from({ length: Math.min(PARALLEL, chunks.length) }, worker));
    return pieces;
}

function closeMap(map) {
    map?.image?.close?.();
    map?.dispose();
}

/** The texture; closed again when `signal` aborted while it was decoded. */
async function loadTexture(view, fetchFile, signal, maxSide) {
    const { texture, textureWidth, textureHeight } = view.scanMesh;
    const blob = await (await fetchOk(fetchFile, scanMeshUrl(view, texture), signal)).blob();
    const scale = Math.min(1, maxSide / Math.max(textureWidth, textureHeight));
    const bitmap = await createImageBitmap(blob, {
        resizeWidth: Math.round(textureWidth * scale),
        resizeHeight: Math.round(textureHeight * scale),
    });
    const map = new THREE.Texture(bitmap);
    if (signal.aborted) {
        closeMap(map);
        throw new Error('the scan mesh load was given up');
    }
    map.flipY = false;
    map.colorSpace = THREE.SRGBColorSpace;
    map.anisotropy = 4;
    map.needsUpdate = true;
    return map;
}

/**
 * The loader createMeshReal takes for view.scanMesh. `maxTexture`: the renderer's largest texture side;
 * `fetchFile(url, signal)`: for tests. The first file that fails aborts the others and frees the texture.
 */
export function scanMesh(view, {
    maxTexture = 4096,
    fetchFile = (url, signal) => fetch(url, { credentials: 'same-origin', signal }),
} = {}) {
    return async (onProgress, signal) => {
        const total = view.scanMesh.chunks.reduce((n, c) => n + (c.bytes || 0), 0);
        const abort = new AbortController();
        signal?.addEventListener('abort', () => abort.abort(), { once: true });
        let loaded = 0, map = null;
        const coarse = typeof matchMedia === 'function' && matchMedia('(pointer: coarse)').matches;
        try {
            const [pieces] = await Promise.all([
                loadPieces(view, fetchFile, abort.signal, n => { loaded += n; onProgress?.(total ? Math.min(1, loaded / total) : null); }),
                loadTexture(view, fetchFile, abort.signal, Math.min(maxTexture, coarse ? SMALL_TEXTURE : Infinity)).then(m => { map = m; }),
            ]);
            if (abort.signal.aborted) throw new Error('the scan mesh load was given up');
            const joined = joinPieces(pieces);
            const geometry = new THREE.BufferGeometry();
            geometry.setAttribute('position', new THREE.BufferAttribute(joined.positions, 3));
            geometry.setAttribute('uv', new THREE.BufferAttribute(joined.uvs, 2, true));
            geometry.setIndex(new THREE.BufferAttribute(joined.index, 1));
            geometry.computeBoundingSphere();
            return new THREE.Mesh(geometry, new THREE.MeshBasicMaterial({ map, side: THREE.DoubleSide }));
        } catch (err) {
            abort.abort();
            closeMap(map);
            throw err;
        }
    };
}
