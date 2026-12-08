// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

// Which photo-real controller the 3D view (wall3d.js) gets: the wall's scan mesh where the viewer has one, with the
// splat standing in when the mesh cannot be shown (wall3d-photo-fallback.js); else the splat (wall3d-splat.js).
// Experimental: a version imported from the scan pipeline brings a glTF mesh instead of a splat (wall3d-mesh.js).
import { createPhotoReal } from './wall3d-splat.js';
import { PhotoRealCancelledError } from './wall3d-splat-fetch.js';
import { createMeshReal, gltfMesh } from './wall3d-mesh.js';
import { scanMesh } from './wall3d-scan-mesh.js';
import { withFallback } from './wall3d-photo-fallback.js';

/**
 * `ctx`: createPhotoReal's context (renderer, scene, view, facetParts, …). `body`: the wall body (wall3d-body.js),
 * hidden with the facets under a mesh, which is opaque and draws its own depth.
 */
export function createPhoto(ctx, body) {
    const { view, renderer } = ctx;
    const meshLoad = view.scanMesh ? scanMesh(view, { maxTexture: renderer.capabilities.maxTextureSize })
        : view.meshUrl && !view.splatUrl ? gltfMesh(view.meshUrl) : null;
    const splat = !meshLoad || view.scanMesh ? createPhotoReal(ctx) : null;
    if (!meshLoad) return splat;
    const cancelled = () => new PhotoRealCancelledError();
    const mesh = createMeshReal({ ...ctx, load: meshLoad, facetParts: [...ctx.facetParts, body.group], cancelled });
    if (splat && !splat.available) splat.dispose();
    return withFallback(mesh, splat?.available ? splat : null, { cancelled });
}
