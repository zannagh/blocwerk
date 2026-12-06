// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

// The photo-real mode drawn from a textured mesh instead of a Gaussian splat: the wall's scan mesh
// (view.scanMesh, wall3d-scan-mesh.js) or, EXPERIMENTAL, the glTF of a version imported from the scan pipeline
// (view.meshUrl). Same surface as createPhotoReal (wall3d-splat.js), so the mode switch, overlay and render loop
// treat it alike; one level, no ladder. Either way the mesh lies in the view's world (wall-geometry mm, z up).

import * as THREE from '../lib/three/three.module.min.js';
import { GLTFLoader } from '../lib/three/loaders/GLTFLoader.js';

/** Loads the glTF at `url` (it carries its own placement and texture URL, ScanMeshFiles on the server). */
export function gltfMesh(url) {
    return onProgress => new GLTFLoader().loadAsync(url, e => onProgress?.(e.total ? e.loaded / e.total : null))
        .then(gltf => {
            gltf.scene.traverse(o => {
                if (o.isMesh && o.material) {
                    o.material = new THREE.MeshBasicMaterial({ map: o.material.map || null, side: THREE.DoubleSide });
                }
            });
            return gltf.scene;
        });
}

/**
 * @param ctx.scene      the view's scene
 * @param ctx.load       (onProgress) → a promise of the mesh (an Object3D in the view's world)
 * @param ctx.facetParts objects hidden while the mesh shows (facets, textures, markers, …)
 * @param ctx.onProgress (fraction 0..1 or null) while the mesh downloads
 * @param ctx.request    asks the render loop for a frame
 */
export function createMeshReal({ scene, load: loadMesh, facetParts, onProgress, request = () => {} }) {
    let mesh = null;
    let loading = null;
    let active = false;
    let broken = false;
    let disposed = false;

    function load() {
        loading ??= loadMesh(onProgress)
            .then(made => {
                mesh = made;
                mesh.visible = false;
                if (disposed) release();
                else scene.add(mesh);
                onProgress?.(null);
            })
            .catch(err => {
                loading = null;   // the next switch tries again
                onProgress?.(null);
                throw err;
            });
        return loading;
    }

    function apply() {
        if (mesh) mesh.visible = active;
        for (const part of facetParts) part.visible = !active;
        request();
    }

    function release() {
        if (!mesh) return;
        scene.remove(mesh);
        mesh.traverse(o => {
            o.geometry?.dispose();
            o.material?.map?.image?.close?.();
            o.material?.map?.dispose();
            o.material?.dispose();
        });
        mesh = null;
    }

    return {
        get available() { return true; },
        get light() { return false; },
        get active() { return active; },
        get loaded() { return !!mesh; },
        get level() { return { index: mesh ? 0 : -1, cap: 0, count: 1, splats: 0, culled: 0, stepping: false, recovering: false }; },
        async setActive(on) {
            if (disposed || on === active) return;
            if (on) {
                if (broken) throw new Error('The mesh view failed on this device.');
                await load();
                if (disposed) return;
            }
            active = on;
            apply();
        },
        cancel() {},
        frame() {},
        get wantsFrames() { return false; },
        get capped() { return false; },
        interact() {},
        get detail() { return 'auto'; },
        get detailChoice() { return false; },
        get highLifts() { return false; },
        set onLevel(fn) { /* one level only */ },
        setDetail() {},
        contextLost: () => false,
        contextRestored: () => {},
        fail() {
            broken = true;
            active = false;
            apply();
        },
        retrySimple: () => false,
        dispose() {
            if (disposed) return;
            disposed = true;
            active = false;
            apply();
            release();
        },
    };
}
