// One hold's 3D shape to turn: the server's own glTF (one mesh, one texture), framed to fit. Draws only on change.

import * as THREE from '../lib/three/three.module.min.js';
import { GLTFLoader } from '../lib/three/loaders/GLTFLoader.js';
import { OrbitControls } from '../lib/three/controls/OrbitControls.js';

const STEP = Math.PI / 12;

const LOAD_MS = 30000;

/**
 * A viewer of the shape at `url` in `stage`, returned at once so that it can be closed while it loads. load() draws it and
 * throws when it can't be loaded or drawn in time; turn(-1 | 1) turns it a step; after dispose() nothing is created.
 */
export function open(stage, url) {
    let closed = false;
    let shown = null;
    return {
        async load() {
            const gltf = await withinTime(new GLTFLoader().loadAsync(url));
            if (!closed) {
                shown = draw(stage, gltf);
            }
        },
        turn(step) {
            shown?.turn(step * STEP, 0);
        },
        dispose() {
            closed = true;
            shown?.dispose();
            shown = null;
        },
    };
}

function withinTime(loading) {
    let timer;
    const late = new Promise((_, reject) => {
        timer = setTimeout(() => reject(new Error('The shape took too long to load.')), LOAD_MS);
    });
    return Promise.race([loading, late]).finally(() => clearTimeout(timer));
}

function draw(stage, gltf) {
    const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    const scene = new THREE.Scene();
    scene.add(new THREE.HemisphereLight(0xffffff, 0x666666, 2.2));
    const camera = new THREE.PerspectiveCamera(35, 1, 0.001, 100);
    const sun = new THREE.DirectionalLight(0xffffff, 1.2);
    sun.position.set(0.5, 1, 1);
    camera.add(sun);
    scene.add(camera, gltf.scene);

    const sphere = new THREE.Box3().setFromObject(gltf.scene).getBoundingSphere(new THREE.Sphere());
    const radius = sphere.radius || 1;
    gltf.scene.position.sub(sphere.center);
    camera.near = radius / 100;
    camera.far = radius * 100;
    camera.position.set(0, radius * 1.2, radius * 3.4);

    stage.appendChild(renderer.domElement);
    const controls = new OrbitControls(camera, renderer.domElement);
    controls.enablePan = false;
    controls.minDistance = radius * 1.5;
    controls.maxDistance = radius * 8;
    const render = () => renderer.render(scene, camera);
    controls.addEventListener('change', render);
    controls.update();

    const resize = () => {
        const width = stage.clientWidth || 1;
        const height = stage.clientHeight || 1;
        renderer.setSize(width, height, false);
        camera.aspect = width / height;
        // A narrow stage needs more distance, or the sides are cut.
        camera.zoom = Math.min(1, camera.aspect);
        camera.updateProjectionMatrix();
        render();
    };
    const observer = new ResizeObserver(resize);
    observer.observe(stage);
    resize();

    const turnBy = (across, down) => {
        const orbit = new THREE.Spherical().setFromVector3(camera.position);
        orbit.theta += across;
        orbit.phi = Math.min(Math.PI - 0.05, Math.max(0.05, orbit.phi + down));
        camera.position.setFromSpherical(orbit);
        controls.update();
    };
    const onKey = e => {
        const turn = { ArrowLeft: [-STEP, 0], ArrowRight: [STEP, 0], ArrowUp: [0, -STEP], ArrowDown: [0, STEP] }[e.key];
        if (!turn) {
            return;
        }

        e.preventDefault();
        turnBy(...turn);
    };
    stage.addEventListener('keydown', onKey);
    stage.dataset.ready = 'true';

    return {
        turn: turnBy,
        dispose() {
            observer.disconnect();
            stage.removeEventListener('keydown', onKey);
            controls.dispose();
            gltf.scene.traverse(o => {
                o.geometry?.dispose();
                o.material?.map?.dispose();
                o.material?.dispose();
            });
            renderer.dispose();
            renderer.forceContextLoss();
            renderer.domElement.remove();
        },
    };
}
