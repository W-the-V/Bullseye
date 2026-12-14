// The shape of a bow at any point of the draw, worked out from its measurements.
//
// Everything is calculated in the bow's own plane: u points to the target, v up, with the grip at (0, 0)
// and lengths in meters. In the scene that is x = sideways, y = v and z = -u.
import * as THREE from '../../lib/three/three.min.js';

const INCH = 0.0254;
const LIMB_STEPS = 28;
const STRING_POINTS = 14;

/** The center line of a solid body with a rounded rectangle around each point. `set` moves it without rebuilding. */
class Loft {
    static SIDES = 12;

    constructor(count, material) {
        this.count = count;
        this.geometry = new THREE.BufferGeometry();
        this.positions = new Float32Array((count * Loft.SIDES + 2) * 3);
        this.geometry.setAttribute('position', new THREE.BufferAttribute(this.positions, 3));
        const index = [];
        for (let ring = 0; ring < count - 1; ring++) {
            for (let side = 0; side < Loft.SIDES; side++) {
                const a = ring * Loft.SIDES + side;
                const b = ring * Loft.SIDES + (side + 1) % Loft.SIDES;
                index.push(a, b, a + Loft.SIDES, b, b + Loft.SIDES, a + Loft.SIDES);
            }
        }
        const [start, end] = [count * Loft.SIDES, count * Loft.SIDES + 1];
        for (let side = 0; side < Loft.SIDES; side++) {
            const next = (side + 1) % Loft.SIDES;
            index.push(start, next, side);
            index.push(end, (count - 1) * Loft.SIDES + side, (count - 1) * Loft.SIDES + next);
        }
        this.geometry.setIndex(index);
        this.mesh = new THREE.Mesh(this.geometry, material);
        this.mesh.castShadow = true;
    }

    /** size(t) gives [half depth in the plane, half width sideways, sideways offset]. */
    set(points, size) {
        const p = this.positions;
        const last = this.count - 1;
        for (let i = 0; i <= last; i++) {
            const [before, after] = [points[Math.max(0, i - 1)], points[Math.min(last, i + 1)]];
            const length = Math.hypot(after[0] - before[0], after[1] - before[1]) || 1;
            const [normalU, normalV] = [(after[1] - before[1]) / length, -(after[0] - before[0]) / length];
            const [depth, width, offset = 0] = size(i / last);
            for (let side = 0; side < Loft.SIDES; side++) {
                const angle = side / Loft.SIDES * Math.PI * 2;
                // Between a circle and a rectangle.
                const round = value => Math.sign(value) * Math.sqrt(Math.abs(value));
                const d = round(Math.cos(angle)) * depth;
                const at = (i * Loft.SIDES + side) * 3;
                p[at] = round(Math.sin(angle)) * width + offset;
                p[at + 1] = points[i][1] + normalV * d;
                p[at + 2] = -(points[i][0] + normalU * d);
            }
        }
        for (const [cap, i] of [[0, 0], [1, last]]) {
            const at = (this.count * Loft.SIDES + cap) * 3;
            p[at] = size(i / last)[2] ?? 0;
            p[at + 1] = points[i][1];
            p[at + 2] = -points[i][0];
        }
        this.geometry.attributes.position.needsUpdate = true;
        this.geometry.computeVertexNormals();
        this.geometry.computeBoundingSphere();
    }
}

/** Evenly spaced points along a line through `points`. */
function resample(points, count) {
    const lengths = [0];
    for (let i = 1; i < points.length; i++) {
        lengths.push(lengths[i - 1] + Math.hypot(points[i][0] - points[i - 1][0], points[i][1] - points[i - 1][1]));
    }
    const result = [];
    for (let i = 0, at = 1; i < count; i++) {
        const wanted = lengths.at(-1) * i / (count - 1);
        while (at < points.length - 1 && lengths[at] < wanted) { at++; }
        const part = lengths[at] === lengths[at - 1] ? 0 : (wanted - lengths[at - 1]) / (lengths[at] - lengths[at - 1]);
        result.push([0, 1].map(k => points[at - 1][k] + (points[at][k] - points[at - 1][k]) * part));
    }
    return result;
}

/** Reads a table of [t, value, ...] rows with smooth steps between them. */
function table(rows, t, column) {
    let i = 1;
    while (i < rows.length - 1 && rows[i][0] < t) { i++; }
    const part = Math.min(1, Math.max(0, (t - rows[i - 1][0]) / (rows[i][0] - rows[i - 1][0])));
    const smooth = part * part * (3 - 2 * part);
    return rows[i - 1][column] + (rows[i][column] - rows[i - 1][column]) * smooth;
}

/** Where f goes from positive to negative. */
function solve(f, low, high) {
    for (let i = 0; i < 36; i++) {
        const middle = (low + high) / 2;
        if (f(middle) > 0) { low = middle; } else { high = middle; }
    }
    return (low + high) / 2;
}

// Height as a share of the riser's half length, then center line u, half depth, half width, sideways offset.
// Above the grip the riser steps aside, so the arrow can leave through the middle of the bow.
const RISERS = {
    recurve: [
        [-1, 0, .020, .021, 0], [-.75, .014, .016, .015, 0], [-.45, .022, .016, .014, 0], [-.3, .010, .020, .015, 0],
        [-.14, 0, .023, .016, 0], [0, .004, .020, .015, -.002], [.12, .020, .015, .009, -.017], [.4, .036, .014, .009, -.017],
        [.65, .034, .016, .011, -.011], [.85, .016, .018, .016, 0], [1, 0, .020, .021, 0]],
    compound: [
        [-1, .075, .020, .024, 0], [-.7, .062, .014, .012, 0], [-.35, .018, .016, .012, 0], [-.14, 0, .021, .015, 0],
        [0, .003, .019, .014, -.002], [.14, .022, .014, .009, -.018], [.5, .058, .013, .009, -.018], [.8, .070, .015, .013, -.006],
        [1, .075, .020, .024, 0]],
};

// How the limbs lean before they are strung, in radians towards the archer, from base (0) to tip (1).
const LIMBS = {
    Recurve: { rest: s => -0.06 - 1.35 * Math.max(0, s - 0.6) / 0.4, width: [.021, .010], depth: [.0065, .0035] },
    Longbow: { rest: () => 0, width: [.015, .007], depth: [.014, .007] },
    Horsebow: { rest: s => 0.10 - 1.05 * Math.min(1, Math.max(0, (s - 0.66) / 0.12)), width: [.018, .006], depth: [.008, .009] },
};

export class BowModel {
    /** @param spec { style, length, brace, color } with lengths in inches. */
    constructor(spec) {
        this.group = new THREE.Group();
        this.style = spec.style;
        this.length = spec.length * INCH;
        this.brace = spec.brace * INCH;
        const isDark = new THREE.Color(spec.color).getHSL({}).l < .15;
        this.materials = {
            main: new THREE.MeshStandardMaterial({ color: spec.color, roughness: .38, metalness: .15 }),
            dark: new THREE.MeshStandardMaterial({ color: isDark ? 0x66717a : 0x1b2024, roughness: .5, metalness: .25 }),
            grip: new THREE.MeshStandardMaterial({ color: 0x2a1c14, roughness: .85 }),
            metal: new THREE.MeshStandardMaterial({ color: 0xaeb6bd, roughness: .3, metalness: .6 }),
            string: new THREE.MeshStandardMaterial({ color: 0xf1e7c8, roughness: .8 }),
        };
        this.string = this.#add(new Loft(STRING_POINTS * 2 - 1, this.materials.string));
        if (this.style === 'Compound') { this.#buildCompound(); } else { this.#buildBending(); }
        this.setDraw(this.brace);
    }

    #add(part) {
        this.group.add(part.mesh);
        return part;
    }

    #addRiser(rows, half, material) {
        const at = i => -1 + 2 * i / 59;
        this.#add(new Loft(60, material)).set(
            Array.from({ length: 60 }, (_, i) => [table(rows, at(i), 1), at(i) * half]),
            t => [2, 3, 4].map(column => table(rows, -1 + 2 * t, column)));
        this.#add(new Loft(14, this.materials.grip)).set(
            Array.from({ length: 14 }, (_, i) => {
                const t = -.36 + .32 * i / 13;
                return [table(rows, t, 1) - .003, t * half];
            }),
            t => [.022 - .005 * Math.abs(2 * t - 1) ** 3, .0175]);
    }

    #buildBending() {
        const limb = LIMBS[this.style];
        const isTakedown = this.style === 'Recurve';
        this.base = isTakedown ? this.length * .18 : .03;
        this.limbLength = (this.length / 2 - this.base) * (isTakedown ? 1.03 : 1.01);
        this.rest = limb.rest;
        if (isTakedown) {
            this.#addRiser(RISERS.recurve, this.base, this.materials.dark);
        } else {
            this.#add(new Loft(12, this.materials.grip)).set(
                Array.from({ length: 12 }, (_, i) => [0, -.09 + .1 * i / 11]), () => [.019, .017]);
            this.#add(new Loft(6, this.materials.main)).set(
                Array.from({ length: 6 }, (_, i) => [0, -.035 + .07 * i / 5]), () => [limb.depth[0], limb.width[0]]);
        }
        this.limbs = [1, -1].map(sign => ({ sign, loft: this.#add(new Loft(LIMB_STEPS + 1, this.materials.main)) }));
        this.limbSize = t => [limb.depth, limb.width].map(([from, to]) => from + (to - from) * t ** 1.4);

        // Strung, the part of the limb nearest to the archer is where the string hangs.
        this.braced = solve(bend => this.brace + Math.min(...this.#limb(bend).map(p => p[0])), -.4, 1.8);
        const points = this.#limb(this.braced);
        const touch = points.reduce((best, p, i) => p[0] < points[best][0] ? i : best, 0);
        this.halfString = points[touch][1] + this.#along(points, touch);
    }

    /** The upper limb, bent by this many radians from base to tip. */
    #limb(bend) {
        const points = [[0, this.base]];
        const step = this.limbLength / LIMB_STEPS;
        for (let i = 1; i <= LIMB_STEPS; i++) {
            const s = (i - .5) / LIMB_STEPS;
            const angle = this.rest(s) + bend * Math.min(1, s * 1.2);
            points.push([points[i - 1][0] - Math.sin(angle) * step, points[i - 1][1] + Math.cos(angle) * step]);
        }
        return points;
    }

    #along(points, from) {
        let length = 0;
        for (let i = from + 1; i < points.length; i++) {
            length += Math.hypot(points[i][0] - points[i - 1][0], points[i][1] - points[i - 1][1]);
        }
        return length;
    }

    /** Where a string pulled tight from the nocking point first touches the limb. */
    #touch(points) {
        let best = points.length - 1;
        let angle = Infinity;
        for (let i = Math.floor(points.length / 2); i < points.length; i++) {
            const a = Math.atan2(points[i][0] - this.nock, points[i][1]);
            if (a < angle) { [best, angle] = [i, a]; }
        }
        return best;
    }

    #buildCompound() {
        const half = this.base = this.length * .36;
        this.#addRiser(RISERS.compound, half, this.materials.main);
        for (const sign of [1, -1]) {
            // A second, outer beam with struts makes the riser stiff without making it heavy.
            const line = i => {
                const t = .22 + .7 * i / 19;
                return [table(RISERS.compound, t * sign, 1), t * half * sign];
            };
            const beam = Array.from({ length: 20 }, (_, i) => [line(i)[0] + .034 * Math.sin(Math.PI * i / 19), line(i)[1]]);
            const offset = sign > 0 ? -.014 : 0;
            this.#add(new Loft(20, this.materials.main)).set(beam, () => [.006, .009, offset]);
            for (const i of [6, 10, 14]) {
                this.#add(new Loft(2, this.materials.main)).set([line(i - 2), beam[i]], () => [.004, .006, offset]);
            }
        }
        this.limbs = [1, -1].map(sign => {
            const cam = new THREE.Group();
            const wheel = new THREE.Mesh(new THREE.CylinderGeometry(.044, .044, .010, 40), this.materials.dark);
            const rim = new THREE.Mesh(new THREE.TorusGeometry(.044, .004, 8, 40), this.materials.main);
            const hub = new THREE.Mesh(new THREE.CylinderGeometry(.010, .010, .046, 16), this.materials.metal);
            const lobe = new THREE.Mesh(new THREE.CylinderGeometry(.024, .024, .014, 24), this.materials.metal);
            wheel.rotation.z = hub.rotation.z = lobe.rotation.z = Math.PI / 2;
            rim.rotation.y = Math.PI / 2;
            lobe.position.y = .014; // Off center, so the turning shows.
            cam.add(wheel, rim, hub, lobe);
            cam.traverse(part => { part.castShadow = true; });
            this.group.add(cam);
            return {
                sign, cam,
                beams: [-1, 1].map(side => ({ side, loft: this.#add(new Loft(10, this.materials.dark)) })),
                cable: this.#add(new Loft(2, this.materials.string)),
            };
        });
    }

    /** Moves the string, with whatever bends along. @param draw how far it is behind the grip, in meters. */
    setDraw(draw) {
        this.nock = -draw;
        const upper = this.style === 'Compound' ? this.#poseCompound(draw) : this.#poseBending();
        const points = resample(upper, STRING_POINTS);
        this.string.set([...points.slice(1).reverse(), ...points.map(([u, v]) => [u, -v])], () => [.0013, .0013]);
    }

    #poseBending() {
        // The string does not stretch, so the limbs bend until it reaches.
        const slack = bend => {
            const points = this.#limb(bend);
            const touch = this.#touch(points);
            return Math.hypot(points[touch][0] - this.nock, points[touch][1]) + this.#along(points, touch) - this.halfString;
        };
        const bend = -this.nock <= this.brace ? this.braced : solve(slack, this.braced, this.braced + 2.4);
        const points = this.#limb(bend);
        for (const limb of this.limbs) {
            limb.loft.set(points.map(([u, v]) => [u, v * limb.sign]), this.limbSize);
        }
        const offset = this.limbSize(1)[0];
        return [[this.nock, 0], ...points.slice(this.#touch(points)).map(([u, v]) => [u - offset, v])];
    }

    #poseCompound(draw) {
        const pulled = Math.max(0, draw - this.brace) / .5;
        const radius = .044;
        const axle = [radius - this.brace - .016 * pulled, this.length / 2 - .022 * pulled];
        const start = [.085, this.base * .96];
        for (const { sign, cam, beams, cable } of this.limbs) {
            cam.position.set(0, axle[1] * sign, -axle[0]);
            cam.rotation.x = -sign * (.4 + pulled * 3.4);
            for (const { side, loft } of beams) {
                loft.set(Array.from({ length: 10 }, (_, i) => {
                    const t = i / 9;
                    return [start[0] + (axle[0] - start[0]) * t, (start[1] + (axle[1] - start[1]) * t + .016 * Math.sin(Math.PI * t)) * sign];
                }), t => [.0065 - .002 * t, .007, side * .016]);
            }
            cable.set([[axle[0] + .020, axle[1] * sign], [axle[0] - .006, -axle[1] * sign]], () => [.0012, .0012, .006 * sign]);
        }
        // The string leaves each wheel where it touches it as a tangent, on the archer's side.
        const [du, dv] = [axle[0] - this.nock, axle[1]];
        const distance = Math.hypot(du, dv);
        const angle = Math.atan2(dv, du) + Math.asin(Math.min(1, radius / distance));
        const reach = Math.sqrt(Math.max(0, distance ** 2 - radius ** 2));
        return [[this.nock, 0], [this.nock + Math.cos(angle) * reach, Math.sin(angle) * reach]];
    }

    /** Puts on a part that screws into the riser. @param kind 'sight' or 'stabilizer' */
    attach(kind) {
        const part = kind === 'sight' ? this.#sight() : this.#stabilizer();
        part.traverse(mesh => { mesh.castShadow = true; });
        this.group.add(part);
    }

    #sight() {
        const part = new THREE.Group();
        const { dark, metal } = this.materials;
        const red = new THREE.MeshStandardMaterial({ color: 0xc4161f, roughness: .4 });
        const height = Math.min(.12, Math.max(.07, this.base * .4));
        const arm = new THREE.Mesh(new THREE.CylinderGeometry(.0022, .0022, .03, 8), metal);
        arm.rotation.z = Math.PI / 2;
        arm.position.set(-.004, height + .02, -.185);
        const ring = new THREE.Mesh(new THREE.TorusGeometry(.010, .0018, 8, 28), dark);
        ring.position.set(.018, height + .02, -.185);
        part.add(
            box(.006, .012, .17, dark, -.03, height, -.105),
            box(.008, .13, .012, dark, -.03, height + .01, -.185),
            box(.018, .022, .018, red, -.024, height + .02, -.185),
            arm, ring);
        return part;
    }

    #stabilizer() {
        const part = new THREE.Group();
        const length = this.style === 'Compound' ? .34 : .72;
        const height = -.42 * Math.min(this.base, .22);
        const front = -.045;
        const yellow = new THREE.MeshStandardMaterial({ color: 0xffd21f, roughness: .6 });
        for (const [radius, size, material, z] of [
            [.007, length, this.materials.dark, front - length / 2],
            [.014, .035, this.materials.metal, front - length - .018],
            [.017, .018, yellow, front - length + .016]]) {
            const mesh = new THREE.Mesh(new THREE.CylinderGeometry(radius, radius, size, 24), material);
            mesh.rotation.x = Math.PI / 2;
            mesh.position.set(0, height, z);
            part.add(mesh);
        }
        return part;
    }
}

function box(width, height, depth, material, x, y, z) {
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(width, height, depth), material);
    mesh.position.set(x, y, z);
    return mesh;
}

/** Frees the graphics memory of an object that has left the scene. */
export function release(object) {
    object.traverse(part => {
        part.geometry?.dispose();
        part.material?.dispose();
    });
}

/** An arrow with its nock at the origin, pointing at the target. @param drawLength in inches */
export function createArrow(spec, drawLength) {
    const arrow = new THREE.Group();
    const length = (drawLength + 1) * INCH;
    const radius = spec.diameter / 2000 * 1.25; // A little thicker than life, to stay visible.
    const material = (color, more) => new THREE.MeshStandardMaterial({ color, roughness: .5, ...more });
    const vane = material(0xc4161f, { side: THREE.DoubleSide });
    const cock = material(0xffd21f, { side: THREE.DoubleSide });
    for (const [geometry, skin, z] of [
        [new THREE.CylinderGeometry(radius, radius, length, 14), material(spec.color), -length / 2],
        [new THREE.CylinderGeometry(radius * .8, radius * 1.15, .018, 12), cock, -.006],
        [new THREE.ConeGeometry(radius * 1.1, .03, 14), material(0xaeb6bd, { metalness: .6 }), -length - .015]]) {
        const mesh = new THREE.Mesh(geometry, skin);
        mesh.rotation.x = -Math.PI / 2;
        mesh.position.z = z;
        arrow.add(mesh);
    }
    const feather = new THREE.ShapeGeometry(new THREE.Shape(
        [[0, 0], [0, .012], [.018, .013], [.062, 0]].map(([x, y]) => new THREE.Vector2(x, y))));
    for (let i = 0; i < 3; i++) {
        const mesh = new THREE.Mesh(feather, i === 0 ? cock : vane);
        mesh.rotation.y = Math.PI / 2;
        mesh.position.set(0, radius * .9, -.026);
        const turned = new THREE.Group();
        turned.rotation.z = Math.PI / 2 + i * Math.PI * 2 / 3;
        turned.add(mesh);
        arrow.add(turned);
    }
    arrow.traverse(part => { part.castShadow = true; });
    arrow.userData.length = length;
    return arrow;
}

export { THREE, INCH };
