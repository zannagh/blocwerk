// One hold's 3D shape to turn: the server's own glTF (one mesh, one texture), framed to fit. Draws only on change.

import * as THREE from '../lib/three/three.module.min.js';
import { GLTFLoader } from '../lib/three/loaders/GLTFLoader.js';
import { OrbitControls } from '../lib/three/controls/OrbitControls.js';

const STEP = Math.PI / 12;

/** Draws the shape at `url` into `stage`. Throws when it can't be loaded or drawn; returns { dispose }. */
export async function mount(stage, url) {
    const gltf = await new GLTFLoader().loadAsync(url);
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
    const draw = () => renderer.render(scene, camera);
    controls.addEventListener('change', draw);
    controls.update();

    const resize = () => {
        const width = stage.clientWidth || 1;
        const height = stage.clientHeight || 1;
        renderer.setSize(width, height, false);
        camera.aspect = width / height;
        // A narrow stage needs more distance, or the sides are cut.
        camera.zoom = Math.min(1, camera.aspect);
        camera.updateProjectionMatrix();
        draw();
    };
    const observer = new ResizeObserver(resize);
    observer.observe(stage);
    resize();

    const onKey = e => {
        const turn = { ArrowLeft: [-STEP, 0], ArrowRight: [STEP, 0], ArrowUp: [0, -STEP], ArrowDown: [0, STEP] }[e.key];
        if (!turn) {
            return;
        }

        e.preventDefault();
        const orbit = new THREE.Spherical().setFromVector3(camera.position);
        orbit.theta += turn[0];
        orbit.phi = Math.min(Math.PI - 0.05, Math.max(0.05, orbit.phi + turn[1]));
        camera.position.setFromSpherical(orbit);
        controls.update();
    };
    stage.addEventListener('keydown', onKey);
    stage.dataset.ready = 'true';

    return {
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
