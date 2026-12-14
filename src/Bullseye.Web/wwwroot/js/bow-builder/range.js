// The shooting range: scenery, the target, the cameras, and the arrow in flight.
import { THREE, INCH, BowModel, createArrow, release } from './bow-model.js';

const BOW_HEIGHT = 1.5;
const TARGET_HEIGHT = 1.3;
const GRIP_TO_PIVOT = 1.75; // Draw length is measured to a point this far in front of the grip.
const RING_COLORS = ['#f7f7f2', '#f7f7f2', '#23272b', '#23272b', '#41a5dc', '#41a5dc', '#e0343c', '#e0343c', '#ffd21f', '#ffd21f'];
const SECONDS_TO_FULL_DRAW = 1;
const MAX_ARROWS = 6;

/** The size of the target face used at a distance, in meters across. */
export const faceSize = distance => distance < 30 ? .4 : 1.22;

/** The score for a spot measured from the center, in meters. Each ring is a tenth of the radius. */
export function scoreAt(x, y, face) {
    const r = Math.hypot(x, y) / (face / 2);
    return r > 1 ? 'M' : r <= .05 ? 'X' : String(Math.min(10, 10 - Math.floor(r * 10 - 1e-9)));
}

export class Range {
    #orbit = { turn: 1.05, tilt: .12, distance: 2.3 };
    #camera = new THREE.PerspectiveCamera(42, 1, .02, 400);
    #scope = new THREE.PerspectiveCamera(20, 1, .1, 60);
    #look = new THREE.Vector3(0, BOW_HEIGHT, 0);
    #lastFrame = 0;
    #phase = 'idle'; // Then drawing, waiting (for the server), flying, landed. Or letting-down, without a shot.
    #pull = 0;
    #dragged = null;
    #held = 0;
    #needsFrame = true;
    #aim = { x: 0, y: 0 };
    #stuck = [];

    /**
     * @param shoot pull => promise of a flight, or of null when that failed
     * @param on { pull(share), landed(result), ready() }
     */
    constructor(canvas, shoot, on) {
        this.canvas = canvas;
        this.shoot = shoot;
        this.on = on;
        this.calm = matchMedia('(prefers-reduced-motion: reduce)');
        this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true });
        this.renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
        this.renderer.shadowMap.enabled = true;
        this.renderer.autoClear = false;
        this.scene = new THREE.Scene();
        this.scene.background = new THREE.Color(0xcfe3ee);
        this.scene.fog = new THREE.Fog(0xcfe3ee, 60, 190);
        this.#buildScenery();
        this.setDistance(18);
        this.#listen();
        new ResizeObserver(() => this.#resize()).observe(canvas);
        this.#resize();
        this.renderer.setAnimationLoop(now => this.#frame(now));
    }

    get isIdle() { return this.#phase === 'idle'; }

    // ---- What is in the scene ----
    #buildScenery() {
        const solid = (color, more) => new THREE.MeshStandardMaterial({ color, roughness: 1, ...more });
        this.scene.add(new THREE.HemisphereLight(0xeaf5ff, 0x6f7f52, 2.1));
        const sun = new THREE.DirectionalLight(0xfff3dc, 2.6);
        sun.position.set(3, 6, 3);
        sun.castShadow = true;
        sun.shadow.mapSize.set(1024, 1024);
        Object.assign(sun.shadow.camera, { left: -1.8, right: 1.8, top: 2.2, bottom: -1.8, near: 1, far: 14 });
        sun.shadow.bias = -.0006;
        sun.shadow.normalBias = .004;
        sun.target.position.set(0, .8, 0);
        this.scene.add(sun, sun.target);

        const ground = new THREE.Mesh(new THREE.PlaneGeometry(500, 500), solid(0x7c9a53));
        ground.rotation.x = -Math.PI / 2;
        ground.receiveShadow = true;
        this.scene.add(ground);

        const white = new THREE.MeshBasicMaterial({ color: 0xf4f6ee });
        for (let z = 0; z <= 90; z += 10) {
            const line = new THREE.Mesh(new THREE.PlaneGeometry(6, .07), white);
            line.rotation.x = -Math.PI / 2;
            line.position.set(0, .01, -z);
            this.scene.add(line);
        }

        // Trees behind and beside the range. The positions are fixed, so it looks the same every time.
        const trees = new THREE.InstancedMesh(new THREE.ConeGeometry(1, 1, 7), solid(0x3f6142, { flatShading: true }), 90);
        const matrix = new THREE.Matrix4();
        for (let i = 0; i < 90; i++) {
            const noise = Math.abs(Math.sin(i * 12.9898) * 43758.5453) % 1;
            const height = 7 + noise * 7;
            const [x, z] = i < 45
                ? [-66 + i * 3, -108 - noise * 14]
                : [(i % 2 ? 1 : -1) * (17 + noise * 12), 8 - (i - 45) * 2.6];
            matrix.compose(new THREE.Vector3(x, height / 2, z), new THREE.Quaternion(), new THREE.Vector3(height * .24, height, height * .24));
            trees.setMatrixAt(i, matrix);
        }
        this.scene.add(trees);

        this.target = new THREE.Group();
        const butt = new THREE.Mesh(new THREE.CylinderGeometry(.68, .68, .18, 48), solid(0xd9b979));
        butt.rotation.x = Math.PI / 2;
        butt.position.z = -.1;
        this.target.add(butt);
        for (const x of [-.45, .45]) {
            const leg = new THREE.Mesh(new THREE.BoxGeometry(.07, 2.1, .07), solid(0x9c6a3a));
            leg.position.set(x, -.35, -.26);
            leg.rotation.z = x * .25;
            this.target.add(leg);
        }
        this.face = new THREE.Mesh(new THREE.PlaneGeometry(1, 1), solid(0xffffff, { map: drawFace(), transparent: true }));
        this.target.add(this.face);
        this.scene.add(this.target);

        this.dot = new THREE.Mesh(
            new THREE.RingGeometry(.7, 1, 32), new THREE.MeshBasicMaterial({ color: 0x00d05a, depthTest: false, transparent: true }));
        this.dot.renderOrder = 10;
        this.dot.layers.set(1); // Only the scope sees it.
        this.#scope.layers.enable(1);
        this.scene.add(this.dot);
    }

    setDistance(distance) {
        this.distance = distance;
        this.faceSize = faceSize(distance);
        this.face.scale.setScalar(this.faceSize * 1.04);
        this.target.position.set(0, TARGET_HEIGHT, -distance);
        this.#scope.position.set(0, TARGET_HEIGHT, -distance + 4.2);
        this.#scope.fov = THREE.MathUtils.radToDeg(Math.atan(this.faceSize * .62 / 4.2)) * 2;
        this.#scope.updateProjectionMatrix();
        this.clearArrows();
    }

    clearArrows() {
        this.#stuck.forEach(arrow => this.#discard(arrow));
        this.#stuck = [];
    }

    #discard(object) {
        this.scene.remove(object);
        release(object);
        this.#needsFrame = true;
    }

    /** @param setup { bow, arrow, drawLength, hasSight, hasStabilizer }. Only while idle. */
    setSetup(setup) {
        if (this.bow) {
            this.#discard(this.bow.group);
            this.#discard(this.nocked);
        }
        this.setup = setup;
        this.bow = new BowModel(setup.bow);
        this.bow.group.position.y = BOW_HEIGHT;
        if (setup.hasSight) { this.bow.attach('sight'); }
        if (setup.hasStabilizer) { this.bow.attach('stabilizer'); }
        this.scene.add(this.bow.group);
        this.fullDraw = Math.max(this.bow.brace + .05, (setup.drawLength - GRIP_TO_PIVOT) * INCH);
        this.#nockArrow();
    }

    #nockArrow() {
        this.nocked = createArrow(this.setup.arrow, this.setup.drawLength);
        this.nocked.position.y = BOW_HEIGHT;
        this.scene.add(this.nocked);
        this.#pose(0);
    }

    #pose(pull) {
        const draw = this.bow.brace + (this.fullDraw - this.bow.brace) * pull;
        this.bow.setDraw(draw);
        this.nocked.position.z = draw;
        this.#needsFrame = true;
    }

    // ---- Shooting ----
    startDraw() {
        if (this.#phase !== 'idle') { return false; }
        this.#phase = 'drawing';
        this.#held = 0;
        this.#dragged = null;
        return true;
    }

    async release() {
        if (this.#phase !== 'drawing') { return; }
        if (this.#pull < .2) { this.letDown(); return; }
        this.#phase = 'waiting';
        const [pull, aim] = [this.#pull, { ...this.#aim }];
        const flight = await this.shoot(pull);
        if (!flight) { this.#phase = 'letting-down'; return; }
        const last = flight.path.at(-1);
        this.flight = {
            path: flight.path, time: 0, end: last[0], pull,
            isShort: last[1] < this.distance - .001,
            x: aim.x * this.distance, y: aim.y * this.distance,
        };
        this.#phase = 'flying';
        this.sinceRelease = 0;
    }

    letDown() {
        if (this.#phase === 'drawing') { this.#phase = 'letting-down'; }
    }

    /** Nobody stands still. It is steadiest a moment after full draw, then the arms get tired. */
    #sway(now) {
        const atFullDraw = Math.max(0, this.#held - SECONDS_TO_FULL_DRAW);
        const size = (.0028 - .0012 * Math.min(1, atFullDraw / 1.2) + .0011 * Math.max(0, atFullDraw - 2.5))
            * (this.setup.hasSight ? 1 : 1.9) * (this.setup.hasStabilizer ? .7 : 1);
        this.#aim.x = size * (Math.sin(now * 2.1) + .5 * Math.sin(now * 4.7 + 1));
        this.#aim.y = size * (Math.sin(now * 1.6 + 2) + .5 * Math.sin(now * 5.3));
    }

    #advance(dt, now) {
        switch (this.#phase) {
            case 'drawing':
                this.#held += dt;
                this.#pull = this.#dragged ?? Math.min(1, this.#pull + dt / SECONDS_TO_FULL_DRAW);
                this.#sway(now);
                this.#pose(this.#pull);
                this.on.pull(this.#pull);
                break;
            case 'letting-down':
                this.#pull = Math.max(0, this.#pull - dt * 2.5);
                this.#pose(this.#pull);
                this.on.pull(this.#pull);
                if (this.#pull === 0) {
                    this.#phase = 'idle';
                    this.on.ready();
                }
                break;
            case 'flying':
                this.#fly(dt);
                break;
            case 'landed':
                this.#vibrate(dt);
                this.wait -= dt;
                if (this.wait <= 0) {
                    this.#phase = 'idle';
                    this.#nockArrow();
                    this.on.ready();
                }
                break;
            default:
                return;
        }
        this.#needsFrame = true;
    }

    /** The string snaps forward and hums. */
    #vibrate(dt) {
        this.sinceRelease += dt;
        const left = this.flight.pull * Math.max(0, 1 - this.sinceRelease / .03);
        const hum = left > 0 ? 0 : .012 * Math.exp(-this.sinceRelease * 9) * Math.abs(Math.sin(this.sinceRelease * 160));
        this.bow.setDraw(this.bow.brace + (this.fullDraw - this.bow.brace) * left + hum);
    }

    #fly(dt) {
        const flight = this.flight;
        this.#pull = 0;
        this.on.pull(0);
        this.#vibrate(dt);
        // Slower than life, or there would be nothing to see. Short flights are slowed down more.
        const speed = Math.min(1, .25 + flight.end * .45);
        flight.time = this.calm.matches ? flight.end : Math.min(flight.end, flight.time + dt * speed);
        let i = 1;
        while (i < flight.path.length - 1 && flight.path[i][0] < flight.time) { i++; }
        const [[t0, x0, y0], [t1, x1, y1]] = [flight.path[i - 1], flight.path[i]];
        const part = (flight.time - t0) / (t1 - t0 || 1);
        const x = x0 + (x1 - x0) * part;
        const share = x / this.distance;
        const direction = new THREE.Vector3(
            flight.x / this.distance, (y1 - y0) / (x1 - x0 || 1) + flight.y / this.distance, -1).normalize();
        this.tip = new THREE.Vector3(flight.x * share, y0 + (y1 - y0) * part + flight.y * share, -x);
        this.nocked.quaternion.setFromUnitVectors(new THREE.Vector3(0, 0, -1), direction);
        this.nocked.position.copy(this.tip).addScaledVector(direction, -this.nocked.userData.length);
        this.nocked.rotateZ(flight.time * 30);
        if (flight.time >= flight.end) { this.#land(direction); }
    }

    #land(direction) {
        const { x, isShort } = this.flight;
        const y = this.tip.y - TARGET_HEIGHT;
        const isPast = !isShort && Math.hypot(x, y) > .68;
        this.nocked.position.addScaledVector(direction, isPast ? 6 : .12);
        this.#stuck.push(this.nocked);
        if (this.#stuck.length > MAX_ARROWS) { this.#discard(this.#stuck.shift()); }
        this.#phase = 'landed';
        this.wait = this.calm.matches ? .4 : 2.4;
        this.on.landed({ score: isShort ? 'M' : scoreAt(x, y, this.faceSize), x, y, fellAt: isShort ? -this.tip.z : null });
    }

    // ---- Cameras ----
    #place(dt) {
        const wanted = new THREE.Vector3();
        const look = new THREE.Vector3();
        const isFollowing = (this.#phase === 'flying' || this.#phase === 'landed') && !this.calm.matches && this.sinceRelease > .05;
        if (isFollowing) {
            const closeness = Math.min(1, Math.max(0, 1 - (this.distance + this.tip.z) / 12));
            wanted.set(this.tip.x + .45 + .4 * closeness, Math.max(.4, this.tip.y + .3), Math.max(-this.distance + 1.9, this.tip.z + 1.7));
            look.set(this.tip.x * .6, this.tip.y, Math.max(-this.distance, this.tip.z - 1.5));
        } else {
            const { turn, tilt, distance } = this.#orbit;
            look.set(0, BOW_HEIGHT - .02, .08);
            wanted.set(Math.sin(turn) * Math.cos(tilt), Math.sin(tilt), Math.cos(turn) * Math.cos(tilt))
                .multiplyScalar(distance * Math.max(1, .95 / this.#camera.aspect)).add(look);
            wanted.y = Math.max(.15, wanted.y);
        }
        const share = this.calm.matches || this.#lastFrame === 0 ? 1 : 1 - Math.exp(-dt * (isFollowing ? 11 : 7));
        if (this.#camera.position.distanceTo(wanted) + this.#look.distanceTo(look) > .0005) { this.#needsFrame = true; }
        this.#camera.position.lerp(wanted, share);
        this.#look.lerp(look, share);
        this.#camera.lookAt(this.#look);
    }

    turn(sideways, upward = 0, zoom = 1) {
        this.#orbit.turn += sideways;
        this.#orbit.tilt = Math.min(1.35, Math.max(-.5, this.#orbit.tilt + upward));
        this.#orbit.distance = Math.min(5, Math.max(.5, this.#orbit.distance * zoom));
        this.#needsFrame = true;
    }

    view(name) {
        Object.assign(this.#orbit, {
            side: { turn: Math.PI / 2, tilt: 0, distance: 2.5 },
            archer: { turn: .18, tilt: .1, distance: 1.9 },
            front: { turn: Math.PI - .5, tilt: .05, distance: 2.4 },
            close: { turn: 1, tilt: .1, distance: .85 },
        }[name]);
        this.#needsFrame = true;
    }

    /** One finger or the mouse turns the view or pulls the string. Two fingers zoom. */
    #listen() {
        const pointers = new Map();
        let gap = 0;
        let pulledFrom = null;
        const add = event => pointers.set(event.pointerId, { x: event.clientX, y: event.clientY });
        this.canvas.addEventListener('pointerdown', event => {
            this.canvas.setPointerCapture(event.pointerId);
            add(event);
            gap = 0;
            if (pointers.size === 1 && this.#isOnString(event) && this.startDraw()) {
                pulledFrom = { x: event.clientX, y: event.clientY };
                this.#dragged = 0;
            }
        });
        this.canvas.addEventListener('pointermove', event => {
            const before = pointers.get(event.pointerId);
            if (!before) {
                this.canvas.classList.toggle('on-string', this.isIdle && this.#isOnString(event));
                return;
            }
            add(event);
            if (pulledFrom) {
                this.#dragged = Math.min(1, Math.hypot(event.clientX - pulledFrom.x, event.clientY - pulledFrom.y) / 170);
            } else if (pointers.size === 1) {
                this.turn((before.x - event.clientX) * .008, (event.clientY - before.y) * .006);
            } else {
                const [a, b] = [...pointers.values()];
                const now = Math.hypot(a.x - b.x, a.y - b.y);
                if (gap) { this.turn(0, 0, gap / now); }
                gap = now;
            }
        });
        const end = event => {
            pointers.delete(event.pointerId);
            gap = 0;
            if (pulledFrom && pointers.size === 0) {
                pulledFrom = null;
                if (event.type === 'pointerup') { this.release(); } else { this.letDown(); }
            }
        };
        this.canvas.addEventListener('pointerup', end);
        this.canvas.addEventListener('pointercancel', end);
        this.canvas.addEventListener('wheel', event => {
            // Scrolling the page past the picture must stay possible.
            if (!event.ctrlKey && document.activeElement !== this.canvas) { return; }
            event.preventDefault();
            this.turn(0, 0, Math.exp(event.deltaY * .001));
        }, { passive: false });
    }

    /** Close to the nocking point, where fingers hold a real string. */
    #isOnString(event) {
        if (!this.bow) { return false; }
        const { left, top, width, height } = this.canvas.getBoundingClientRect();
        const spot = new THREE.Vector3(0, BOW_HEIGHT, -this.bow.nock).project(this.#camera);
        return Math.hypot(
            event.clientX - left - (spot.x + 1) / 2 * width,
            event.clientY - top - (1 - spot.y) / 2 * height) < 34;
    }

    // ---- Drawing the picture ----
    #resize() {
        const { clientWidth: width, clientHeight: height } = this.canvas;
        if (width === 0 || height === 0) { return; }
        this.renderer.setSize(width, height, false);
        this.#camera.aspect = width / height;
        this.#camera.updateProjectionMatrix();
        this.#needsFrame = true;
    }

    /** Draws only when something moved, so an open page does not drain the battery. */
    #frame(now) {
        const dt = this.#lastFrame === 0 ? 0 : Math.min(.05, (now - this.#lastFrame) / 1000);
        if (!this.bow) { return; }
        this.#advance(dt, now / 1000);
        if (this.#needsFrame) {
            this.#needsFrame = false;
            this.#place(dt);
            this.#render();
        }
        this.#lastFrame = now;
    }

    #render() {
        const { clientWidth: width, clientHeight: height } = this.canvas;
        this.renderer.setScissorTest(false);
        this.renderer.setViewport(0, 0, width, height);
        this.renderer.clear();
        this.renderer.render(this.scene, this.#camera);

        this.dot.visible = (this.#phase === 'drawing' || this.#phase === 'waiting') && this.#pull > .5;
        this.dot.position.set(this.#aim.x * this.distance, TARGET_HEIGHT + this.#aim.y * this.distance, -this.distance + .02);
        this.dot.scale.setScalar(this.faceSize * .05);
        const size = Math.round(Math.min(width * .34, height * .4, 220));
        const corner = [width - size - 12, height - size - 12, size, size];
        this.renderer.setScissorTest(true);
        this.renderer.setScissor(...corner);
        this.renderer.setViewport(...corner);
        this.renderer.clear();
        this.renderer.render(this.scene, this.#scope);
    }
}

function drawFace() {
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = 1024;
    const context = canvas.getContext('2d');
    context.translate(512, 512);
    const ring = (share, fill, line) => {
        context.beginPath();
        context.arc(0, 0, 512 / 1.04 * share, 0, Math.PI * 2);
        if (fill) { context.fillStyle = fill; context.fill(); }
        context.strokeStyle = line;
        context.lineWidth = 3;
        context.stroke();
    };
    RING_COLORS.forEach((color, i) => ring(1 - i / 10, color, i === 2 || i === 3 ? '#f7f7f2' : '#23272b'));
    ring(.05, null, '#23272b');
    const texture = new THREE.CanvasTexture(canvas);
    texture.colorSpace = THREE.SRGBColorSpace;
    texture.anisotropy = 8;
    return texture;
}
